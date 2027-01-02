"""Builds the system component of the speed-up and lets a small stand-in for the game load it, the way the game does.

Needs rustc for Windows, from RUSTC or the path. Runs in well under a minute.
"""
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent / 'system_clock'
RUSTC = os.environ.get('RUSTC') or shutil.which('rustc')
COMMAND, STATUS = b'APXS', b'APXR'
ENABLED, RESET, SHUTDOWN = 1, 2, 4


def build(source, kind, name, out, *more):
    subprocess.run([RUSTC, '--edition', '2024', '--crate-type', kind, '--crate-name', name, '-C', 'opt-level=2',
                    '-C', 'target-feature=+crt-static', '-L', str(out), '--out-dir', str(out), *more, str(HERE / source)], check=True)


@unittest.skipUnless(os.name == 'nt' and RUSTC, 'rustc for Windows is needed')
class SystemClockTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory()
        cls.at = Path(cls.temp.name)
        given = os.environ.get('XINGSHU_SYSTEM_CLOCK')
        if given:
            shutil.copy2(given, cls.at / 'version.dll')
        else:
            build('version.rs', 'cdylib', 'version', cls.at)
            # The stand-ins are linked against the real one.
            (cls.at / 'version.dll.lib').unlink()
        build('test_player.rs', 'cdylib', 'UnityPlayer', cls.at)
        shutil.copy2(cls.at / 'UnityPlayer.dll', cls.at / 'GameAssembly.dll')
        shutil.copy2(cls.at / 'UnityPlayer.dll', cls.at / 'Sound.dll')
        build('test_game.rs', 'bin', 'game', cls.at)

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def setUp(self):
        self.temp_folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp_folder.cleanup)
        self.talk = Path(self.temp_folder.name) / 'XingShuNativeSpeed'
        self.sequence = 0

    def start(self):
        env = dict(os.environ, TEMP=self.temp_folder.name, TMP=self.temp_folder.name)
        self.game = subprocess.Popen([str(self.at / 'game.exe')], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, env=env, cwd=self.at)
        self.addCleanup(self.leave)
        self.folder = self.talk / self.game.stdout.readline().split()[1]
        # The plugin does not say anything before either.
        self.status()

    def leave(self):
        self.game.stdin.close()
        code = self.game.wait(10)
        self.game.stdout.close()
        self.assertEqual(code, 0)

    def ask(self, text):
        self.game.stdin.write(text + '\n')
        self.game.stdin.flush()
        return self.game.stdout.readline().split()

    def wait(self, milliseconds=300):
        """How often each clock went round for one real second: four of the engine, then code, host program, wall."""
        found = [float(each) for each in self.ask(f'wait {milliseconds}')]
        # found[6] is SystemTime::now() (wall clock); found[5] is the main game executable's QPC (also accelerated).
        return [each / found[6] for each in found]

    def status(self):
        for _ in range(200):
            try:
                raw = (self.folder / 'status.bin').read_bytes()
                if len(raw) == 40:
                    names = ('magic', 'version', 'heard', 'flags', 'configured', 'effective', 'error', 'can', 'managed')
                    return dict(zip(names, struct.unpack('<4sIQIffiII', raw)))
            except OSError:
                pass
            time.sleep(.01)
        self.fail('no status')

    def write(self, raw):
        """Over the old one in place, as the plugin does."""
        (self.folder / 'command.tmp').write_bytes(raw)
        shutil.copyfile(self.folder / 'command.tmp', self.folder / 'command.bin')
        (self.folder / 'command.tmp').unlink()

    def say(self, flags, speed, sequence=None):
        self.sequence = self.sequence + 1 if sequence is None else sequence
        self.write(struct.pack('<4sIQIf', COMMAND, 1, self.sequence, flags, speed))
        end = time.monotonic() + 3
        while time.monotonic() < end:
            status = self.status()
            if status['heard'] == self.sequence:
                return status
            time.sleep(.002)
        self.fail(f'not heard: {status}')

    def near(self, rates, *wanted):
        for i, (rate, each) in enumerate(zip(rates, wanted)):
            # Two of the clocks only move every 16 ms.
            self.assertAlmostEqual(rate, each, delta=each * (.13 if i in (1, 2) else .04), msg=f'clock {i} of {rates}')

    def test_only_the_game_is_faster_and_only_when_asked(self):
        self.start()
        self.assertEqual(self.ask('load GameAssembly.dll'), ['true'])
        first = self.status()
        self.assertEqual((first['magic'], first['version'], first['heard'], first['flags'], first['effective'], first['error'], first['can'], first['managed']),
                         (STATUS, 1, 0, 0, 1, 0, 0x1f, 1))
        self.near(self.wait(), 1, 1, 1, 1, 1, 1, 1)
        for speed in (2, .5, 10, 100, 3.25):
            said = self.say(ENABLED, speed)
            self.assertEqual((said['flags'], said['configured'], said['effective'], said['error']), (ENABLED, speed, speed, 0))
            self.near(self.wait(), speed, speed, speed, speed, speed, speed, 1)
        said = self.say(0, 4)
        self.assertEqual((said['flags'], said['configured'], said['effective']), (0, 4, 1))
        self.near(self.wait(), 1, 1, 1, 1, 1, 1, 1)
        self.say(ENABLED, 5)
        said = self.say(RESET, 1)
        self.assertEqual((said['flags'], said['configured'], said['effective']), (0, 1, 1))
        self.say(ENABLED, 5)
        self.assertEqual(self.say(SHUTDOWN, 1)['effective'], 1)
        self.near(self.wait(), 1, 1, 1, 1, 1, 1, 1)

    def test_other_libraries_keep_their_clock(self):
        self.start()
        self.assertEqual(self.ask('load Sound.dll'), ['true'])
        self.say(ENABLED, 4)
        self.near(self.wait(), 4, 4, 4, 4, 1, 4, 1)

    def test_crash_handler_does_not_open_ipc_session(self):
        env = dict(os.environ, TEMP=self.temp_folder.name, TMP=self.temp_folder.name)
        crash_exe = self.at / 'UnityCrashHandler64.exe'
        if not crash_exe.exists():
            shutil.copy2(self.at / 'game.exe', crash_exe)
        proc = subprocess.Popen([str(crash_exe)], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, env=env, cwd=self.at)
        try:
            pid = proc.stdout.readline().split()[1]
            time.sleep(.25)
            self.assertFalse((self.talk / pid / 'status.bin').exists())
        finally:
            proc.stdin.close()
            self.assertEqual(proc.wait(10), 0)
            proc.stdout.close()

    def test_what_makes_no_sense_leaves_the_original_speed(self):
        self.start()
        self.say(ENABLED, 6)
        for speed in (100.5, float('nan'), float('inf'), .2, 0, -1):
            said = self.say(ENABLED, speed)
            self.assertEqual((said['error'], said['configured'], said['effective'], said['flags']), (-4, 6, 1, 0), speed)
        self.near(self.wait(), 1, 1, 1, 1)
        good = self.say(ENABLED, 2)
        self.assertEqual((good['error'], good['effective']), (0, 2))
        for raw, code in ((b'APXS\1\0', -1), (struct.pack('<4sIQIf', b'XXXX', 1, 90, 1, 3), -2), (struct.pack('<4sIQIf', COMMAND, 2, 91, 1, 3), -3)):
            self.write(raw)
            time.sleep(.2)
            now = self.status()
            self.assertEqual((now['error'], now['heard'], now['effective']), (code, good['heard'], 2))
        # An old one is not followed again.
        self.write(struct.pack('<4sIQIf', COMMAND, 1, good['heard'], ENABLED, 9))
        time.sleep(.15)
        self.assertEqual(self.status()['effective'], 2)
        self.assertEqual(self.say(ENABLED, 3)['error'], 0)

    def test_what_an_earlier_game_left_is_gone(self):
        dead = self.talk / '4294967290'
        other = self.talk / 'notes'
        kept = self.talk / '4294967286'
        mine = self.talk / str(os.getpid())
        for folder in (dead, other, kept, mine):
            folder.mkdir(parents=True)
            (folder / 'status.bin').write_bytes(b'old')
        (kept / 'something.txt').write_text('not ours')
        self.start()
        self.assertFalse(dead.exists())
        self.assertTrue((other / 'status.bin').exists() and (kept / 'something.txt').exists() and (mine / 'status.bin').exists())

    def test_time_never_runs_back_nor_jumps(self):
        self.start()
        self.say(ENABLED, 2)
        self.game.stdin.write('race 3000\n')
        self.game.stdin.flush()
        end = time.monotonic() + 2.7
        changes = 0
        while time.monotonic() < end:
            for speed in (10, .25, 1, 7.5):
                self.say(ENABLED, speed)
                changes += 1
        back, jump, asked = self.game.stdout.readline().split()
        print(f'\n{changes} changes, asked {int(asked):,} times')
        self.assertGreaterEqual(int(back), 0)
        # A thread that is put aside between its two looks sees a little more.
        self.assertLess(float(jump), .5)
        self.assertGreater(changes, 10)

    def test_it_hears_at_once(self):
        self.start()
        took = []
        for i in range(40):
            begin = time.perf_counter()
            self.say(ENABLED, 2 + i % 3)
            took.append(time.perf_counter() - begin)
        took.sort()
        print(f'\nheard after {took[20] * 1000:.0f} ms, at most {took[-1] * 1000:.0f} ms')
        self.assertLess(took[20], .1)

    def test_the_real_library_answers(self):
        self.start()
        ours = int(self.ask('version kernel32.dll')[0])
        self.assertEqual(ours >> 16, 10)
        self.assertEqual(self.ask('version no-such-file.dll'), ['0'])

    def test_exports_are_those_of_windows(self):
        def exports(path):
            raw = Path(path).read_bytes()
            u16, u32 = (lambda at: struct.unpack_from('<H', raw, at)[0]), (lambda at: struct.unpack_from('<I', raw, at)[0])
            head = u32(0x3c)
            sections = [struct.unpack_from('<4I', raw, head + 24 + u16(head + 20) + i * 40 + 8) for i in range(u16(head + 6))]
            place = lambda at: next(at - start + data for size, start, _, data in sections if start <= at < start + size)
            table = place(u32(head + 24 + 112))
            names = place(u32(table + 32))
            return {raw[place(u32(names + i * 4)):].split(b'\0', 1)[0].decode() for i in range(u32(table + 24))}
        real = exports(Path(os.environ['SystemRoot']) / 'System32/version.dll')
        self.assertLessEqual(real, exports(self.at / 'version.dll'))


if __name__ == '__main__':
    unittest.main(verbosity=1)
