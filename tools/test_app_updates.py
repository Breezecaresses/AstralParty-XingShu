"""Exercise signed updates and portable rollback in isolated directories, never installed games."""
import base64
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import time
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]


class AppUpdates(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='xingshu-update-tests-')
        cls.root = Path(cls.temp.name)
        cls.key, cls.secret = cls.root / 'test.jks', cls.root / 'password'
        cls.secret.write_text('fixture-only-password', encoding='ascii')
        subprocess.run(['keytool', '-genkeypair', '-keystore', str(cls.key), '-alias', 'xingshu', '-keyalg', 'RSA', '-keysize', '2048',
                        '-validity', '2', '-dname', 'CN=Isolated Update Test', '-storepass:file', str(cls.secret), '-keypass:file', str(cls.secret)], check=True, capture_output=True)
        cls.cert = cls.root / 'certificate.txt'
        cls.cert.write_bytes(subprocess.check_output(['java', str(ROOT / 'tools/SignUpdate.java'), str(cls.key), str(cls.secret)]))
        harness = cls.root / 'Harness.cs'
        harness.write_text('''using System;using System.IO;using System.Text;using System.Linq;using System.Diagnostics;using System.Threading;using System.Threading.Tasks;using System.Collections.Generic;
class FakeMetadata {
 internal Dictionary<string,object> Config; internal int Canceled,Active,MaxActive; internal List<string> Calls=new List<string>(),Downloads=new List<string>();
 internal async Task<HubUpdater.DownloadSource> Probe(string url,long size,CancellationToken cancellation) {
  var timer=Stopwatch.StartNew();await Fetch(url,1048576,cancellation);
  var rule=Rule(url);
  return new HubUpdater.DownloadSource { Url=url,Ranges=false,BytesPerSecond=rule.ContainsKey("speed")?Convert.ToDouble(rule["speed"]):1048576000.0/Math.Max(1,timer.ElapsedMilliseconds) };
 }
 internal Dictionary<string,object> Rule(string url) {
  foreach(Dictionary<string,object> r in (System.Collections.IEnumerable)Config["rules"])
   if(url.Contains(HubUpdater.S(r,"match"))&&(!r.ContainsKey("host")||new Uri(url).Host==HubUpdater.S(r,"host")))return r;
  return HubUpdater.Object("{\\"delay\\":5,\\"status\\":503}");
 }
 internal void Download(string url,string destination,long size,string hash) {
  string host=new Uri(url).Host;Downloads.Add(host);File.WriteAllText(destination,"partial");
  if(Config.ContainsKey("failDownloadHost")&&HubUpdater.S(Config,"failDownloadHost")==host)throw new HubUpdater.TransportException("fixture download interrupted",0,null);
  if(Config.ContainsKey("integrityFailure")&&Convert.ToBoolean(Config["integrityFailure"]))throw new Exception("更新文件 SHA256 校验失败");
  File.WriteAllText(destination,"complete");
 }
 internal async Task<byte[]> Fetch(string url,long limit,CancellationToken cancellation) {
  lock(Calls)Calls.Add(url);
  Dictionary<string,object> rule=Rule(url);
  bool track=rule.ContainsKey("track")&&Convert.ToBoolean(rule["track"]);
  if(track)lock(Calls) { Active++;MaxActive=Math.Max(Active,MaxActive); }
  try {
   await Task.Delay(Convert.ToInt32(rule["delay"]),rule.ContainsKey("ignoreCancellation")&&Convert.ToBoolean(rule["ignoreCancellation"])?CancellationToken.None:cancellation);
   if(rule.ContainsKey("redirectTo"))HubUpdater.ResolveRedirectUrl(new Uri(url),HubUpdater.S(rule,"redirectTo"));
   if(rule.ContainsKey("status"))throw new HubUpdater.TransportException("fixture network failure",Convert.ToInt32(rule["status"]),null);
   byte[] bytes=Encoding.UTF8.GetBytes(HubUpdater.S(rule,"body"));
   if(bytes.Length>limit)throw new Exception("fixture response limit");
   return bytes;
  } catch(OperationCanceledException) { Interlocked.Increment(ref Canceled);throw; }
  finally { if(track)lock(Calls)Active--; }
 }
}
class FakeRanges {
 internal Dictionary<string,object> Config;internal byte[] Payload;internal int Active,MaxActive;
 internal bool FailedOnce;
 internal List<Dictionary<string,object>> Calls=new List<Dictionary<string,object>>();
 internal async Task<byte[]> Fetch(string url,long offset,int count,long size,CancellationToken cancellation) {
  string host=new Uri(url).Host;
  lock(Calls) {Active++;MaxActive=Math.Max(Active,MaxActive);Calls.Add(new Dictionary<string,object>{{"host",host},{"offset",offset},{"count",count}});}
  try {
   await Task.Delay(40,cancellation);
   bool transient=false;
   lock(Calls)if(offset==0&&Config.ContainsKey("failOnce")&&Convert.ToBoolean(Config["failOnce"])&&!FailedOnce){FailedOnce=true;transient=true;}
   if(transient)throw new HubUpdater.TransportException("fixture transient disconnect",0,null);
   if(Config.ContainsKey("allFail")&&Convert.ToBoolean(Config["allFail"]))throw new HubUpdater.TransportException("fixture all ranges unavailable",0,null);
   if(offset==0&&Config.ContainsKey("failHost")&&HubUpdater.S(Config,"failHost")==host)throw new HubUpdater.TransportException("fixture interrupted range",0,null);
   var bytes=new byte[count];Array.Copy(Payload,offset,bytes,0,count);
   if(Config.ContainsKey("tamper")&&Convert.ToBoolean(Config["tamper"]))bytes[0]^=1;
   return bytes;
  }finally {lock(Calls)Active--;}
 }
}
class Harness { static int Main(string[] a) { try {
 Console.OutputEncoding=new UTF8Encoding(false);
 if(a[0]=="check") {
  var fake=new FakeMetadata { Config=HubUpdater.Object(File.ReadAllText(a[1])) };var timer=Stopwatch.StartNew();
  var result=HubUpdater.Check(HubUpdater.N(fake.Config,"current"),Convert.ToBoolean(fake.Config["preview"]),fake.Fetch,Convert.ToInt32(fake.Config["timeout"]));
  Console.WriteLine(HubUpdater.Json.Serialize(new { result=result,elapsedMs=timer.ElapsedMilliseconds,canceled=fake.Canceled,maxActive=fake.MaxActive,calls=fake.Calls.ToArray() }));return 0;
 }
 if(a[0]=="download") {
  var fake=new FakeMetadata { Config=HubUpdater.Object(File.ReadAllText(a[1])) };var timer=Stopwatch.StartNew();
  var urls=((System.Collections.IEnumerable)fake.Config["urls"]).Cast<string>().ToList();
  string destination=Path.Combine(Path.GetDirectoryName(a[1]),"download.zip");
  try {
   string host=HubUpdater.DownloadWithFallback(urls,destination,100000,new String('a',64),fake.Probe,fake.Download);
   Console.WriteLine(HubUpdater.Json.Serialize(new { host=host,elapsedMs=timer.ElapsedMilliseconds,canceled=fake.Canceled,downloads=fake.Downloads,probes=fake.Calls,content=File.ReadAllText(destination) }));return 0;
  }catch(Exception e){Console.WriteLine(HubUpdater.Json.Serialize(new { error=e.Message,downloads=fake.Downloads }));return 2;}
 }
 if(a[0]=="probe-header")HubUpdater.ValidateDownloadProbe(Int32.Parse(a[1]),Int64.Parse(a[2]),a[3]=="-"?null:a[3],Int64.Parse(a[4]));
 if(a[0]=="range-header")HubUpdater.ValidateDownloadRange(Int32.Parse(a[1]),Int64.Parse(a[2]),a[3],Int64.Parse(a[4]),Int32.Parse(a[5]),Int64.Parse(a[6]));
 if(a[0]=="parallel-choice") {
  var sources=new[]{new HubUpdater.DownloadSource { Ranges=false,BytesPerSecond=Double.Parse(a[1]) },new HubUpdater.DownloadSource { Ranges=true,BytesPerSecond=Double.Parse(a[2]) }};
  Console.WriteLine(HubUpdater.ShouldDownloadParallel(sources,10000000)?"parallel":"stream");return 0;
 }
 if(a[0]=="parallel") {
  var config=HubUpdater.Object(File.ReadAllText(a[1]));var timer=Stopwatch.StartNew();
  var fake=new FakeRanges {Config=config,Payload=File.ReadAllBytes(HubUpdater.S(config,"payload"))};
  string destination=HubUpdater.S(config,"destination");
  var sources=new List<HubUpdater.DownloadSource>{
   new HubUpdater.DownloadSource { Url="https://edgeone.gh-proxy.org/fixture",Ranges=true,BytesPerSecond=4000000 },
   new HubUpdater.DownloadSource { Url="https://gh-proxy.org/fixture",Ranges=true,BytesPerSecond=2000000 }};
  if(config.ContainsKey("oneSource")&&Convert.ToBoolean(config["oneSource"]))sources.RemoveAt(1);
  try {
   string host=HubUpdater.DownloadParallelAsync(sources,destination,fake.Payload.Length,HubUpdater.S(config,"hash"),fake.Fetch).GetAwaiter().GetResult();
   Console.WriteLine(HubUpdater.Json.Serialize(new {host=host,sha256=HubUpdater.Hash(destination),elapsedMs=timer.ElapsedMilliseconds,maxActive=fake.MaxActive,calls=fake.Calls}));return 0;
  }catch(Exception e){Console.WriteLine(HubUpdater.Json.Serialize(new {error=e.Message,elapsedMs=timer.ElapsedMilliseconds,calls=fake.Calls}));return 2;}
 }
 if(a[0]=="wire") return (int)typeof(HubUpdater).GetMethod("Main",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).Invoke(null,new object[]{new[]{"--apply"}});
 else if(a[0]=="wire-recover") return (int)typeof(HubUpdater).GetMethod("Main",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).Invoke(null,new object[]{new[]{"--recover"}});
 else if(a[0]=="hold-lock") {
  using(var f=new FileStream(Path.Combine(a[1],".xingshu-update.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)) {
   Console.WriteLine("LOCKED");Console.Out.Flush();Console.In.ReadLine();
  }
  return 0;
 }
 else if(a[0]=="verify") HubUpdater.Verify(File.ReadAllText(a[1]),a[2]);
 else if(a[0]=="manifest") { Console.WriteLine(HubUpdater.ManifestName(a[1].Split(','))??"NONE");return 0; }
 else if(a[0]=="hosts") {
  Console.WriteLine((HubUpdater.IsAllowedUpdateHost("api.github.com")&&HubUpdater.IsAllowedUpdateHost("github.com")&&HubUpdater.IsAllowedUpdateHost("astralparty-xingshu.lanxichaxu.cn")&&HubUpdater.IsAllowedUpdateHost("gh-proxy.com")&&HubUpdater.IsAllowedUpdateHost("edgeone.gh-proxy.org")&&HubUpdater.IsAllowedUpdateHost("gh-proxy.org")&&HubUpdater.IsAllowedUpdateHost("ghfast.top")&&!HubUpdater.IsAllowedUpdateHost("evil.example")&&!HubUpdater.IsAllowedUpdateHost("gh-proxy.com.evil.example")&&!HubUpdater.IsAllowedUpdateHost("astralparty-xingshu.lanxichaxu.cn.evil.example"))?"ALLOW_OK":"ALLOW_BAD");
  var c1=HubUpdater.CandidateUrls("https://github.com/Breezecaresses/AstralParty-XingShu/releases/download/v0.1.3/a.zip",42,false);
  var c2=HubUpdater.CandidateUrls("https://github.com/Breezecaresses/AstralParty-XingShu/releases/download/v0.1.3/a.zip",42,true);
  Console.WriteLine(String.Join("|",c1));
  Console.WriteLine(String.Join("|",c2));
  Console.WriteLine(String.Join(",",HubUpdater.ParseAtomTags("<a href='/Breezecaresses/AstralParty-XingShu/releases/tag/v0.1.3'/><a href='/Breezecaresses/AstralParty-XingShu/releases/tag/v0.1.3-test.1'/>",false,8)));
  return 0;
 }
 else if(a[0]=="extract") { var m=HubUpdater.Verify(File.ReadAllText(a[3]),a[4]); HubUpdater.Extract(a[1],a[2],m); }
 else if(a[0]=="cache") {
  var manifest=HubUpdater.Object(File.ReadAllText(a[2]));
  Console.WriteLine(HubUpdater.MatchesCache(a[1],manifest,a[3],a[4],true)?"hit":"miss");return 0;
 }
 else if(a[0]=="history") {
  for(int i=1;i<=102;i++)HubUpdater.AppendHistory(a[1],i==102?"rolledBack":"installed","old","v"+i,"fixture",0);
 }
 else if(a[0]=="progress") {
  typeof(HubUpdater).GetField("reportTransfer",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).SetValue(null,true);
  HubUpdater.Transfer(1000,0,true,false);
  HubUpdater.Transfer(1000,400,false,false);
  HubUpdater.Transfer(1000,600,false,false);
  HubUpdater.Transfer(1000,0,true,false);
  HubUpdater.Transfer(1000,1000,true,true);
  return 0;
 }
 else if(a[0]=="locked-commit") {
  var files=HubUpdater.Json.Deserialize<Dictionary<string,string>>(File.ReadAllText(a[3]));
  FileStream held=null;
  try {
   HubUpdater.ApplyDesktop(a[1],a[2],files,a[4],false,0,() => {
    held=new FileStream(Path.Combine(a[1],".xingshu-updates","pending.bin"),FileMode.Open,FileAccess.Read,FileShare.Read);
   });
  } finally { if(held!=null)held.Dispose(); }
 }
 else if(a[0]=="retire") {
  var files=HubUpdater.Json.Deserialize<Dictionary<string,string>>(File.ReadAllText(a[2]));
  HubUpdater.RetireDamagedRecords(a[1],a[3]=="installed",files);
 }
 else if(a[0]=="closed") {
  Console.WriteLine(HubUpdater.ClosedNormally(a[1]=="probe",a[2]=="warned",Int32.Parse(a[3]),a[4],42)?"ok":"failed");
  return 0;
 }
 else if(a[0]=="temporary-lock") {
  var files=HubUpdater.Json.Deserialize<Dictionary<string,string>>(File.ReadAllText(a[3]));
  using(var held=File.OpenRead(Path.Combine(a[1],"Hub","xingshu-hub.exe"))) {
   var release=Task.Run(() => { Thread.Sleep(400); held.Dispose(); });
   HubUpdater.ApplyDesktop(a[1],a[2],files,a[4],false,0);
   release.Wait();
  }
 }
 else if(a[0]=="interrupt") {
  var files=HubUpdater.Json.Deserialize<Dictionary<string,string>>(File.ReadAllText(a[3]));
  HubUpdater.ApplyDesktop(a[1],a[2],files,a[4],a[5]=="installed",0,() => Environment.Exit(73));
 }
 else if(a[0]=="recover") HubUpdater.Recover(a[1],a[2]=="installed");
 else if(a[0]=="protocol") { Console.WriteLine(HubUpdater.UsesReceipt(a[1])?"receipt":"legacy");return 0; }
 else if(a[0]=="startup-failure") {
  var files=HubUpdater.Json.Deserialize<Dictionary<string,string>>(File.ReadAllText(a[3]));
  HubUpdater.ApplyDesktop(a[1],a[2],files,a[4],a[5]=="installed",0,() => { throw new IOException("fixture startup failure"); });
 }
 else if(a[0]=="prune") HubUpdater.PruneBackups(a[1]);
 else if(a[0]=="space") {
  var files=HubUpdater.Json.Deserialize<Dictionary<string,string>>(File.ReadAllText(a[3]));
  Console.WriteLine(HubUpdater.InstallBytes(a[1],a[2],files.Keys,a[4]=="installed"));return 0;
 }
 else if(a[0]=="confirm") {
  var data=HubUpdater.Object(File.ReadAllText(a[1]));
  HubUpdater.ConfirmRelease((Dictionary<string,object>)data["staged"],(Dictionary<string,object>)data["latest"],a[2],true,a[3]=="yes");
 }
 else if(a[0]=="confirm-manual") {
  var data=HubUpdater.Object(File.ReadAllText(a[1]));
  HubUpdater.ConfirmRelease((Dictionary<string,object>)data["staged"],(Dictionary<string,object>)data["latest"],a[2],false,a[3]=="yes");
 }
 else if(a[0]=="apply" || a[0]=="installed") { var files=HubUpdater.Json.Deserialize<Dictionary<string,string>>(File.ReadAllText(a[3])); HubUpdater.ApplyDesktop(a[1],a[2],files,a[4],a[0]=="installed",Int32.Parse(a[5])); }
 Console.WriteLine("PASS");return 0;
 }catch(Exception e){Console.WriteLine(e.Message);return 2;} } }
''', encoding='utf-8')
        cls.exe = cls.root / 'tests.exe'
        compiler = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        subprocess.run([str(compiler), '/nologo', '/codepage:65001', '/main:Harness', '/reference:System.Web.Extensions.dll', '/reference:System.Security.dll',
                        '/reference:System.Windows.Forms.dll', '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll',
                        '/resource:' + str(cls.cert) + ',update-cert', '/out:' + str(cls.exe), str(ROOT / 'tools/HubUpdater.cs'), str(harness)], check=True)

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def fixture(self, extra=None, local=False):
        import uuid
        folder = self.root / uuid.uuid4().hex
        folder.mkdir()
        exe = b'MZ non-executable isolated fixture'
        version = '0.0.0-fixture.1'
        release = {'Version': version, 'HubSha256': hashlib.sha256(exe).hexdigest()}
        if local:
            release['LocalWorktreeCandidate'] = True
        archive = folder / 'desktop.zip'
        with zipfile.ZipFile(archive, 'w') as z:
            z.writestr('XingShu_fixture/Hub/xingshu-hub.exe', exe)
            z.writestr('XingShu_fixture/release.json', json.dumps(release))
            for path, content in (extra or {}).items():
                z.writestr(path, content)
        component = {'asset': 'desktop.zip', 'size': archive.stat().st_size, 'sha256': hashlib.sha256(archive.read_bytes()).hexdigest()}
        m = {'schema': 1, 'repository': 'Breezecaresses/AstralParty-XingShu', 'tag': 'v' + version, 'version': version,
             'sequence': 1, 'notes': 'Isolated fixture', 'desktop': component,
             'android': {'asset': 'phone.apk', 'size': 1, 'sha256': 'a' * 64, 'versionCode': 1}}
        return folder, archive, m

    def sign(self, folder, m):
        payload, signature = folder / 'payload.json', folder / 'signature.txt'
        payload.write_text(json.dumps(m, ensure_ascii=False), encoding='utf-8')
        subprocess.run(['java', str(ROOT / 'tools/SignUpdate.java'), str(self.key), str(self.secret), str(payload), str(signature)], check=True, capture_output=True)
        envelope = folder / 'envelope.json'
        envelope.write_text(json.dumps({'payload': base64.b64encode(payload.read_bytes()).decode(), 'signature': signature.read_text()}), encoding='utf-8')
        return envelope

    def run_case(self, *args, ok=True):
        p = subprocess.run([str(self.exe), *map(str, args)], capture_output=True, text=True, encoding='utf-8', errors='replace')
        self.assertEqual(p.returncode == 0, ok, p.stdout + p.stderr)
        return p.stdout

    def test_signed_manifest_and_tamper(self):
        folder, archive, m = self.fixture()
        envelope = self.sign(folder, m)
        self.run_case('verify', envelope, m['tag'])
        e = json.loads(envelope.read_text())
        e['payload'] = base64.b64encode(b'{}').decode()
        envelope.write_text(json.dumps(e))
        self.run_case('verify', envelope, m['tag'], ok=False)

    def test_distribution_zip_does_not_change_signed_update_targets(self):
        from prepare_update_release import verify_assets
        folder, archive, m = self.fixture()
        phone_apk, phone_zip = folder / 'phone.apk', folder / 'android.zip'
        phone_apk.write_bytes(b'isolated APK download')
        with zipfile.ZipFile(phone_zip, 'w') as package:
            package.writestr('phone.apk', phone_apk.read_bytes())
            package.writestr('manual/__data', b'isolated manual payload')
        m['android'].update(size=phone_apk.stat().st_size, sha256=hashlib.sha256(phone_apk.read_bytes()).hexdigest())
        envelope = self.sign(folder, m)
        self.run_case('verify', envelope, m['tag'])
        verify_assets(m, [archive, phone_zip, phone_apk])
        self.assertEqual(m['desktop']['asset'], archive.name)
        self.assertEqual(m['android']['asset'], phone_apk.name)

    def test_desktop_only_manifest_and_extraction(self):
        from prepare_update_release import verify_assets
        folder, archive, m = self.fixture()
        del m['android']
        envelope = self.sign(folder, m)
        self.run_case('verify', envelope, m['tag'])
        self.run_case('extract', archive, folder / 'stage', envelope, m['tag'])
        verify_assets(m, [archive])
        # Desktop-only updates must not use the legacy name read by old Android installers.
        self.assertEqual(self.run_case('manifest', 'xingshu-desktop-update.json'), 'xingshu-desktop-update.json\n')
        self.assertEqual(self.run_case('manifest', 'xingshu-update.json'), 'xingshu-update.json\n')
        self.assertEqual(self.run_case('manifest', 'xingshu-update.json,xingshu-desktop-update.json'), 'xingshu-desktop-update.json\n')
        self.assertEqual(self.run_case('manifest', 'XingShu_Desktop.zip'), 'NONE\n')

    def test_present_android_component_still_requires_matching_identity(self):
        folder, _, m = self.fixture()
        m['android']['versionCode'] = 2
        self.run_case('verify', self.sign(folder, m), m['tag'], ok=False)

    def test_missing_desktop_component_is_rejected(self):
        folder, _, m = self.fixture()
        del m['desktop']
        self.run_case('verify', self.sign(folder, m), m['tag'], ok=False)

    def test_repository_tag_size_and_downgrade_identity(self):
        for key, value in [('repository', 'other/repo'), ('tag', 'vother'), ('sequence', -1), ('version', 'other')]:
            folder, archive, m = self.fixture()
            m[key] = value
            envelope = self.sign(folder, m)
            self.run_case('verify', envelope, 'v0.0.0-fixture.1', ok=False)

    def test_signed_repository_aliases_survive_rename_and_still_require_signature(self):
        from prepare_update_release import SIGNED_REPOSITORY
        self.assertEqual(SIGNED_REPOSITORY, 'Breezecaresses/Xingshu-hub')
        for repository in ('Breezecaresses/Xingshu-hub', 'Breezecaresses/AstralParty-XingShu'):
            folder, _, manifest = self.fixture()
            manifest['repository'] = repository
            envelope = self.sign(folder, manifest)
            self.run_case('verify', envelope, manifest['tag'])
            # The production verifier must continue to enforce the pinned RSA identity.
            encoded = json.loads(envelope.read_text())
            encoded['payload'] = base64.b64encode(b'{}').decode()
            envelope.write_text(json.dumps(encoded))
            self.run_case('verify', envelope, manifest['tag'], ok=False)

    def test_valid_zip_and_corrupt_download(self):
        folder, archive, m = self.fixture()
        envelope = self.sign(folder, m)
        self.run_case('extract', archive, folder / 'stage', envelope, m['tag'])
        archive.write_bytes(archive.read_bytes() + b'bad')
        self.run_case('extract', archive, folder / 'bad', envelope, m['tag'], ok=False)

    def test_traversal_duplicates_unapproved_paths_and_local_candidate(self):
        for path in ['XingShu_fixture/Hub/../../escape.exe', 'XingShu_fixture/Hub/XINGSHU-HUB.EXE',
                     'XingShu_fixture/Android/CON.txt', 'XingShu_fixture/evil.exe', 'other/Android/x',
                     'XingShu_fixture/Android/bad:stream', 'XingShu_fixture/Android/trailing.']:
            folder, archive, m = self.fixture({path: b'bad'})
            envelope = self.sign(folder, m)
            self.run_case('extract', archive, folder / 'stage', envelope, m['tag'], ok=False)
            self.assertFalse((folder / 'escape.exe').exists())
        folder, archive, m = self.fixture(local=True)
        self.run_case('extract', archive, folder / 'stage', self.sign(folder, m), m['tag'], ok=False)

    def apply_fixture(self):
        folder, _, _ = self.fixture()
        current, stage = folder / 'current', folder / 'stage'
        backup = current / '.xingshu-updates' / ('20261216000000-' + 'a' * 32)
        (current / 'Hub').mkdir(parents=True)
        stage.mkdir()
        (current / 'Hub/xingshu-hub.exe').write_bytes(b'old hub')
        (current / 'user-file.txt').write_bytes(b'keep')
        files = {}
        for path in ['Hub/xingshu-hub.exe', 'Android/new.apk', 'release.json']:
            target = stage / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(b'new ' + path.encode())
            files[path] = hashlib.sha256(target.read_bytes()).hexdigest()
        manifest = folder / 'files.json'
        manifest.write_text(json.dumps(files))
        return current, stage, manifest, backup

    def test_cache_reuse_requires_signature_scope_channel_and_exact_hash(self):
        folder, archive, release = self.fixture()
        manifest = folder / 'release-check.json'
        manifest.write_text(json.dumps(release))
        plan = dict(tag=release['tag'], envelope=self.sign(folder, release).read_text(),
                    channel='stable', installationId='a')
        (folder / 'plan.json').write_text(json.dumps(plan))
        package = folder / 'update.zip'
        data = archive.read_bytes()
        package.write_bytes(data)
        self.assertEqual(self.run_case('cache', folder, manifest, 'stable', 'a').strip(), 'hit')
        self.assertEqual(self.run_case('cache', folder, manifest, 'stable', 'b').strip(), 'miss')
        self.assertEqual(self.run_case('cache', folder, manifest, 'preview', 'a').strip(), 'miss')
        package.write_bytes(bytes([data[0] ^ 1]) + data[1:])
        self.assertEqual(self.run_case('cache', folder, manifest, 'stable', 'a').strip(), 'miss')
        package.write_bytes(data)
        (folder / 'plan.json').write_text(json.dumps({**plan, 'envelope': '{}'}))
        self.assertEqual(self.run_case('cache', folder, manifest, 'stable', 'a').strip(), 'miss')

    def test_history_is_bounded_and_includes_rollback_details(self):
        path = self.root / 'history.json'
        self.run_case('history', path)
        history = json.loads(path.read_text('utf-8'))
        self.assertEqual(len(history), 100)
        self.assertEqual(history[0]['version'], 'v3')
        self.assertEqual(history[-1]['status'], 'rolledBack')
        self.assertEqual(history[-1]['previous'], 'old')
        self.assertEqual(history[-1]['detail'], 'fixture')
        self.assertTrue(history[-1]['at'].endswith('Z'))

    def test_transfer_counts_written_bytes_and_resets_on_fallback(self):
        events = [json.loads(line)['progress'] for line in self.run_case('progress').splitlines()]
        self.assertEqual(events[0]['downloaded'], 0)
        self.assertEqual(events[-3]['downloaded'], 1000)
        self.assertEqual(events[-2]['downloaded'], 0)
        self.assertTrue(events[-1]['verifying'])
        self.assertTrue(all(0 <= event['downloaded'] <= event['total'] for event in events))

    def test_retired_files_require_a_matching_inventory_and_are_recoverable(self):
        for scenario in ('normal', 'modified', 'rollback', 'interrupt', 'untrusted'):
            current, stage, manifest, first = self.apply_fixture()
            self.run_case('apply', current, stage, manifest, first, 0)
            obsolete = current / 'Android/new.apk'
            before = obsolete.read_bytes()
            user = current / 'Android/user.apk'
            user.write_bytes(b'local')
            if scenario == 'modified':
                obsolete.write_bytes(b'customized')
            if scenario == 'untrusted':
                (first / 'committed.bin').write_bytes(b'broken')
            files = json.loads(manifest.read_text())
            del files['Android/new.apk']
            for name in files:
                content = b'second ' + name.encode()
                (stage / name).write_bytes(content)
                files[name] = hashlib.sha256(content).hexdigest()
            manifest.write_text(json.dumps(files))
            second = first.parent / ('20261217000000-' + 'b' * 32)
            if scenario == 'interrupt':
                self.run_case('interrupt', current, stage, manifest, second, 'portable', ok=False)
                self.assertFalse(obsolete.exists())
                self.run_case('recover', current, 'portable')
            elif scenario == 'rollback':
                self.run_case('startup-failure', current, stage, manifest, second, 'portable', ok=False)
            else:
                self.run_case('apply', current, stage, manifest, second, 0)
            self.assertEqual(user.read_bytes(), b'local')
            if scenario == 'normal':
                self.assertFalse(obsolete.exists())
                self.assertEqual((second / 'Android/new.apk').read_bytes(), before)
            else:
                self.assertEqual(obsolete.read_bytes(), b'customized' if scenario == 'modified' else before)

    def test_apply_preserves_unmanaged_files_and_backup(self):
        current, stage, manifest, backup = self.apply_fixture()
        self.run_case('apply', current, stage, manifest, backup, 0)
        self.assertEqual((current / 'user-file.txt').read_bytes(), b'keep')
        self.assertEqual((backup / 'Hub/xingshu-hub.exe').read_bytes(), b'old hub')
        self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), (stage / 'Hub/xingshu-hub.exe').read_bytes())

    def test_installed_hub_only_replaces_executable(self):
        current, stage, manifest, backup = self.apply_fixture()
        (current / 'xingshu-hub.exe').write_bytes(b'old install')
        (current / 'uninstall.exe').write_bytes(b'uninstaller')
        self.run_case('installed', current, stage, manifest, backup, 0)
        self.assertEqual((current / 'xingshu-hub.exe').read_bytes(), (stage / 'Hub/xingshu-hub.exe').read_bytes())
        self.assertEqual((backup / 'xingshu-hub.exe').read_bytes(), b'old install')
        self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), b'old hub')
        self.assertEqual((current / 'uninstall.exe').read_bytes(), b'uninstaller')
        self.assertEqual((current / 'user-file.txt').read_bytes(), b'keep')
        self.assertFalse((current / 'release.json').exists())
        self.assertFalse((current / 'Android').exists())

    def test_installed_hub_rollback_and_tamper(self):
        current, stage, manifest, backup = self.apply_fixture()
        exe = current / 'xingshu-hub.exe'
        exe.write_bytes(b'original')
        self.run_case('installed', current, stage, manifest, backup, 1, ok=False)
        self.assertEqual(exe.read_bytes(), b'original')
        (stage / 'Hub/xingshu-hub.exe').write_bytes(b'changed')
        self.run_case('installed', current, stage, manifest, backup / 'again', 0, ok=False)
        self.assertEqual(exe.read_bytes(), b'original')

    def test_new_process_exiting_before_confirmation_restores_both_layouts(self):
        for layout in ('installed', 'portable'):
            current, stage, manifest, backup = self.apply_fixture()
            exe = current / 'xingshu-hub.exe'
            exe.write_bytes(b'installed')
            out = self.run_case('startup-failure', current, stage, manifest, backup, layout, ok=False)
            self.assertIn('fixture startup failure', out)
            self.assertFalse((backup / 'completed.txt').exists())
            self.assertEqual(exe.read_bytes(), b'installed')
            self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), b'old hub')
            self.assertEqual((current / 'user-file.txt').read_bytes(), b'keep')
            self.assertFalse((current / 'Android/new.apk').exists())
            self.assertFalse((current / 'release.json').exists())

    def test_pruning_only_removes_old_complete_backups(self):
        parent = self.root / 'backups'
        dirs = [parent / ('20261212000000-' + str(i) * 32) for i in range(5)]
        for i, folder in enumerate(dirs):
            folder.mkdir(parents=True)
            (folder / 'before.json').write_text('{}')
            if i != 4:
                stamp = folder / 'completed.txt'
                stamp.write_text('ok')
                os.utime(stamp, (1700000000 + i * 10,) * 2)
        (parent / 'personal').mkdir()
        self.run_case('prune', parent)
        self.assertEqual(set(parent.iterdir()), {dirs[2], dirs[3], dirs[4], parent / 'personal'})

    def test_space_includes_old_files_and_rollback_copy(self):
        current, stage, manifest, _ = self.apply_fixture()
        (current / 'xingshu-hub.exe').write_bytes(b'123456')
        size = int(self.run_case('space', current, stage, manifest, 'installed'))
        self.assertEqual(size, 12 + (stage / 'Hub/xingshu-hub.exe').stat().st_size)
        size = int(self.run_case('space', current, stage, manifest, 'portable'))
        self.assertEqual(size, 14 + sum((stage / path).stat().st_size for path in json.loads(manifest.read_text())))

    def test_final_release_check_requires_matching_signed_identity_and_channel(self):
        folder, _, staged = self.fixture()
        data = folder / 'release-check.json'
        latest = dict(available=True, release=staged, channel='stable', checkWarning=None)

        def check(channel='stable', allow='no', ok=False, **changes):
            data.write_text(json.dumps(dict(staged=staged, latest={**latest, **changes})))
            self.run_case('confirm', data, channel, allow, ok=ok)

        check(ok=True)
        check(available=False, release=None)
        check(release={**staged, 'sequence': 2})
        check(release={**staged, 'desktop': {**staged['desktop'], 'sha256': '0' * 64}})
        check(checkWarning='incomplete')
        latest['channel'] = 'preview'
        check()
        check('preview')
        check('preview', 'yes', ok=True)
        latest['channel'] = 'unknown'
        check('unknown', 'yes')

    def test_short_lived_read_lock_does_not_abort_replacement(self):
        current, stage, manifest, backup = self.apply_fixture()
        self.run_case('temporary-lock', current, stage, manifest, backup)
        self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), b'new Hub/xingshu-hub.exe')
        self.assertEqual((backup / 'Hub/xingshu-hub.exe').read_bytes(), b'old hub')
        self.assertFalse((backup.parent / 'pending.bin').exists())

    def interrupted_update(self, layout):
        current, stage, manifest, backup = self.apply_fixture()
        (current / 'xingshu-hub.exe').write_bytes(b'installed')
        # Exit the fixture process without executing a catch/finally or starting any executable.
        result = subprocess.run([str(self.exe), 'interrupt', str(current), str(stage), str(manifest),
                                 str(backup), layout], capture_output=True)
        self.assertEqual(result.returncode, 73, result.stdout)
        self.assertTrue((backup.parent / 'pending.bin').is_file())
        return current, backup

    def test_fresh_process_recovers_interrupted_install_and_portable(self):
        for layout in ('installed', 'portable'):
            current, backup = self.interrupted_update(layout)
            self.run_case('recover', current, layout)
            self.assertEqual((current / 'xingshu-hub.exe').read_bytes(), b'installed')
            self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), b'old hub')
            self.assertEqual((current / 'user-file.txt').read_bytes(), b'keep')
            self.assertFalse((current / 'Android/new.apk').exists())
            self.assertFalse((current / 'release.json').exists())
            self.assertFalse((backup.parent / 'pending.bin').exists())

    def test_interrupted_recovery_can_resume_after_partial_restore(self):
        current, backup = self.interrupted_update('portable')
        (current / 'Android/new.apk').unlink()
        (current / 'Hub/xingshu-hub.exe').write_bytes(b'old hub')
        self.run_case('recover', current, 'portable')
        self.assertFalse((current / 'release.json').exists())
        self.assertFalse((backup.parent / 'pending.bin').exists())

    def test_recovery_rejects_modified_journal_backup_or_target_before_any_rewrite(self):
        for problem in ('record', 'backup', 'target', 'layout'):
            current, backup = self.interrupted_update('portable')
            record = backup.parent / 'pending.bin'
            if problem == 'record':
                record.write_bytes(b'bad record')
                (backup.parent / 'pending-copy.bin').write_bytes(b'bad copy')
            if problem == 'backup':
                (backup / 'Hub/xingshu-hub.exe').write_bytes(b'not the original')
            if problem == 'target':
                (current / 'release.json').write_bytes(b'changed elsewhere')
            self.run_case('recover', current, 'installed' if problem == 'layout' else 'portable', ok=False)
            self.assertTrue(record.exists())
            self.assertTrue((current / 'Android/new.apk').exists())
            self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), b'new Hub/xingshu-hub.exe')

    def test_early_close_requires_user_signal_matching_process_and_clean_exit(self):
        for mode, warning, code, signal, expected in [
            ('main', 'early', 0, '42', 'ok'), ('main', 'early', 1, '42', 'failed'),
            ('main', 'early', 0, '41', 'failed'), ('main', 'early', 0, '', 'failed'),
            ('probe', 'early', 0, '42', 'failed'), ('main', 'warned', 0, '42', 'failed'),
        ]:
            self.assertEqual(self.run_case('closed', mode, warning, code, signal).strip(), expected)

    def test_corrupt_primary_uses_protected_copy_and_preserves_original(self):
        current, backup = self.interrupted_update('portable')
        (backup.parent / 'pending.bin').write_bytes(b'bad record')
        self.run_case('recover', current, 'portable')
        self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), b'old hub')
        self.assertEqual(next(backup.glob('damaged-*.bin')).read_bytes(), b'bad record')
        self.assertFalse((backup.parent / 'pending.bin').exists())
        self.assertFalse((backup.parent / 'pending-copy.bin').exists())

    def test_repair_only_retires_corrupt_records_after_all_files_match(self):
        for layout in ('installed', 'portable'):
            current, backup = self.interrupted_update(layout)
            manifest = current.parent / 'files.json'
            record = backup.parent / 'pending.bin'
            record.write_bytes(b'bad record')
            (backup.parent / 'pending-copy.bin').write_bytes(b'bad copy')
            target = current / ('xingshu-hub.exe' if layout == 'installed' else 'Android/new.apk')
            correct = target.read_bytes()
            target.write_bytes(b'changed elsewhere')
            self.run_case('retire', current, manifest, layout, ok=False)
            self.assertTrue(record.exists())
            self.assertEqual(target.read_bytes(), b'changed elsewhere')
            target.write_bytes(correct)
            self.run_case('retire', current, manifest, layout)
            self.assertFalse(record.exists())
            damaged = next(backup.parent.glob('damaged-*'))
            self.assertEqual((damaged / 'pending.bin').read_bytes(), b'bad record')
            self.assertEqual((damaged / 'pending-copy.bin').read_bytes(), b'bad copy')

    def test_restart_keeps_confirmed_build_if_final_rename_failed(self):
        for corrupt in (False, True):
            current, stage, manifest, backup = self.apply_fixture()
            self.run_case('locked-commit', current, stage, manifest, backup)
            record = backup.parent / 'pending.bin'
            self.assertTrue(record.exists())
            self.assertTrue((backup / 'started.bin').exists())
            if corrupt:
                record.write_bytes(b'bad record')
            self.run_case('recover', current, 'portable')
            self.assertFalse(record.exists())
            self.assertTrue((backup / 'completed.txt').exists())
            self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), (stage / 'Hub/xingshu-hub.exe').read_bytes())
            self.assertTrue((current / 'Android/new.apk').exists())

    def test_invalid_confirmation_or_changed_files_never_trigger_blind_rollback(self):
        for change in ('proof', 'file'):
            current, stage, manifest, backup = self.apply_fixture()
            self.run_case('locked-commit', current, stage, manifest, backup)
            target = backup / 'started.bin' if change == 'proof' else current / 'release.json'
            target.write_bytes(b'changed')
            self.run_case('recover', current, 'portable', ok=False)
            self.assertTrue((backup.parent / 'pending.bin').exists())
            self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), (stage / 'Hub/xingshu-hub.exe').read_bytes())

    def test_legacy_and_receipt_protocols(self):
        folder, _, _ = self.fixture()
        release = folder / 'release.json'
        release.write_text('{}')
        self.assertEqual(self.run_case('protocol', folder).strip(), 'legacy')
        release.write_text(json.dumps({'HubUpdateProtocol': 1}))
        self.assertEqual(self.run_case('protocol', folder).strip(), 'receipt')
        release.write_text(json.dumps({'HubUpdateProtocol': 2}))
        self.run_case('protocol', folder, ok=False)

    def test_partial_failure_rolls_back(self):
        current, stage, manifest, backup = self.apply_fixture()
        self.run_case('apply', current, stage, manifest, backup, 2, ok=False)
        self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), b'old hub')
        self.assertFalse((current / 'Android/new.apk').exists())
        self.assertFalse((current / 'release.json').exists())

    def test_corrupted_stage_does_not_write(self):
        current, stage, manifest, backup = self.apply_fixture()
        (stage / 'release.json').write_bytes(b'tampered')
        self.run_case('apply', current, stage, manifest, backup, 0, ok=False)
        self.assertEqual((current / 'Hub/xingshu-hub.exe').read_bytes(), b'old hub')
        self.assertFalse((current / 'Android/new.apk').exists())

    def test_gui_parent_uses_utf8_in_both_directions(self):
        # CREATE_NO_WINDOW reproduces a real GUI parent's GBK default. Exercise the actual
        # entry point with a missing plan: no network, no UI, no package file is modified.
        cache = self.root / '中文目录'
        request = json.dumps({'cache': str(cache), 'root': str(self.root)}, ensure_ascii=False) + '\n'
        result = subprocess.run([str(self.exe), 'wire'], input=request.encode('utf-8'), capture_output=True,
                                creationflags=subprocess.CREATE_NO_WINDOW)
        self.assertEqual(result.returncode, 1)
        error = json.loads(result.stdout.decode('utf-8'))['error']
        self.assertIn('中文目录', error)

    def test_domestic_mirror_allowlist_and_atom_tags(self):
        out = self.run_case('hosts').splitlines()
        self.assertEqual(out[0], 'ALLOW_OK')
        c1 = out[1].split('|')
        c2 = out[2].split('|')
        self.assertTrue(c1[0].startswith('https://api.github.com/repos/Breezecaresses/AstralParty-XingShu/releases/assets/42'))
        self.assertIn('https://edgeone.gh-proxy.org/https://github.com/Breezecaresses/AstralParty-XingShu/releases/download/v0.1.3/a.zip', c1)
        self.assertEqual(c2[0], 'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/desktop-releases/v0.1.3/a.zip')
        self.assertIn('https://gh-proxy.com/https://github.com/Breezecaresses/AstralParty-XingShu/releases/download/v0.1.3/a.zip', c2)
        self.assertEqual(out[3], 'v0.1.3')

    def test_official_mirror_latest_json_wins_without_hitting_github(self):
        folder, _, m = self.fixture()
        m.update(version='0.0.1', tag='v0.0.1', sequence=1)
        m['android']['versionCode'] = 1
        env = json.loads(self.sign(folder, m).read_text())
        latest_body = json.dumps({'tag': m['tag'], 'prerelease': False, 'envelope': env})
        result = self.check_fixture([
            {'match': '/desktop-releases/latest.json', 'host': 'astralparty-xingshu.lanxichaxu.cn', 'delay': 10, 'body': latest_body},
        ])
        self.assertTrue(result['result']['available'])
        self.assertEqual(result['result']['release']['sequence'], 1)
        self.assertIn('astralparty-xingshu.lanxichaxu.cn', result['result']['downloadSource'])
        self.assertFalse(any('api.github.com' in u for u in result['calls']))

    def test_official_mirror_tampered_signature_is_fatal(self):
        releases, manifests, _ = self.release_fixtures(1)
        folder, _, m = self.fixture()
        m.update(version='0.0.2', tag='v0.0.2', sequence=2)
        m['android']['versionCode'] = 2
        env = json.loads(self.sign(folder, m).read_text())
        env['payload'] = base64.b64encode(b'{}').decode()
        bad_latest = json.dumps({'tag': m['tag'], 'prerelease': False, 'envelope': env})
        output = self.check_fixture([
            {'match': '/desktop-releases/latest.json', 'host': 'astralparty-xingshu.lanxichaxu.cn', 'delay': 10, 'body': bad_latest},
            {'match': '/releases?', 'host': 'api.github.com', 'delay': 10, 'body': json.dumps(releases)},
            *manifests,
        ], ok=False)
        self.assertIn('签名校验失败', output)

    def test_official_mirror_prerelease_skipped_when_preview_disabled(self):
        releases, manifests, _ = self.release_fixtures(1)
        folder, _, m = self.fixture()
        m.update(version='0.0.2-beta.1', tag='v0.0.2-beta.1', sequence=2)
        m['android']['versionCode'] = 2
        env = json.loads(self.sign(folder, m).read_text())
        preview_latest = json.dumps({'tag': m['tag'], 'prerelease': True, 'envelope': env})
        result = self.check_fixture([
            {'match': '/desktop-releases/latest.json', 'host': 'astralparty-xingshu.lanxichaxu.cn', 'delay': 10, 'body': preview_latest},
            {'match': '/releases?', 'host': 'api.github.com', 'delay': 20, 'body': json.dumps(releases)},
            *manifests,
        ], preview=False)
        self.assertEqual(result['result']['release']['sequence'], 1)
        self.assertEqual(result['result']['release']['tag'], 'v0.0.1')

    def release_fixtures(self, count=1):
        releases, rules, manifests = [], [], []
        for i in range(count):
            folder, _, m = self.fixture()
            m.update(version=f'0.0.{i + 1}', tag=f'v0.0.{i + 1}', sequence=i + 1)
            m['android']['versionCode'] = i + 1
            body = self.sign(folder, m).read_text()
            manifests.append(body)
            releases.append({'tag_name': m['tag'], 'draft': False, 'prerelease': False,
                             'assets': [{'name': 'xingshu-update.json', 'id': (i + 1) * 10},
                                        {'name': m['desktop']['asset'], 'id': (i + 1) * 10 + 1}]})
            rules.append({'match': '/download/' + m['tag'] + '/', 'host': 'edgeone.gh-proxy.org',
                          'delay': 30, 'body': body, 'track': True})
        return releases, rules, manifests

    def check_fixture(self, rules, *, current=0, preview=True, timeout=2500, ok=True):
        import uuid
        config = self.root / (uuid.uuid4().hex + '.json')
        config.write_text(json.dumps({'rules': rules, 'current': current, 'preview': preview, 'timeout': timeout}), encoding='utf-8')
        started = time.monotonic()
        output = self.run_case('check', config, ok=ok)
        self.assertLess(time.monotonic() - started, timeout / 1000 + 1.5, output)
        return json.loads(output) if ok else output

    def test_slow_official_route_does_not_delay_fast_domestic_route(self):
        releases, manifests, _ = self.release_fixtures()
        result = self.check_fixture([
            {'match': '/releases?', 'host': 'api.github.com', 'delay': 5000, 'body': json.dumps(releases)},
            {'match': '/releases?', 'host': 'edgeone.gh-proxy.org', 'delay': 20, 'body': json.dumps(releases)},
            *manifests,
        ])
        self.assertTrue(result['result']['available'])
        self.assertIsNone(result['result']['checkWarning'])
        self.assertEqual(result['result']['release']['sequence'], 1)
        self.assertIn('edgeone.gh-proxy.org', result['result']['downloadSource'])
        self.assertGreaterEqual(result['canceled'], 1)
        self.assertLess(result['elapsedMs'], 1500)

    def test_slow_first_mirror_does_not_block_other_mirrors(self):
        releases, manifests, _ = self.release_fixtures()
        manifests[0]['host'] = 'gh-proxy.org'
        result = self.check_fixture([
            {'match': '', 'host': 'edgeone.gh-proxy.org', 'delay': 5000, 'status': 503},
            {'match': '/releases?', 'host': 'gh-proxy.org', 'delay': 20, 'body': json.dumps(releases)},
            *manifests,
        ])
        self.assertIn('gh-proxy.org', result['result']['downloadSource'])
        self.assertGreaterEqual(result['canceled'], 1)
        self.assertLess(result['elapsedMs'], 1500)

    def test_manifests_run_in_parallel_and_select_greatest_signed_sequence(self):
        releases, manifests, _ = self.release_fixtures(6)
        for rule in manifests:
            rule['delay'] = 200
        # API order deliberately disagrees with signed sequence order.
        releases = [releases[2], releases[5], releases[1], releases[4], releases[0], releases[3]]
        result = self.check_fixture([
            {'match': '/releases?', 'host': 'api.github.com', 'delay': 20, 'body': json.dumps(releases)},
            *manifests,
        ])
        self.assertEqual(result['result']['release']['sequence'], 6)
        self.assertEqual(result['maxActive'], 4)
        self.assertLess(result['elapsedMs'], 1100)

    def test_overall_deadline_also_bounds_uncooperative_transport(self):
        output = self.check_fixture([{'match': '', 'delay': 5000, 'body': '[]', 'ignoreCancellation': True}],
                                    timeout=350, ok=False)
        self.assertIn('超时', output)

    def test_incomplete_check_never_reports_no_updates(self):
        releases, manifests, _ = self.release_fixtures(2)
        result = self.check_fixture([
            {'match': '/releases?', 'host': 'api.github.com', 'delay': 20, 'body': json.dumps(releases)},
            manifests[0],
        ], current=1)
        self.assertFalse(result['result']['available'])
        self.assertTrue(result['result']['checkWarning'])
        self.assertIn('尚未完成', result['result']['message'])
        self.assertNotIn('没有比当前版本更新', result['result']['message'])

    def test_tampered_fast_manifest_cannot_fall_back_to_older_release(self):
        releases, manifests, _ = self.release_fixtures(2)
        envelope = json.loads(manifests[1]['body'])
        envelope['payload'] = base64.b64encode(b'{}').decode()
        manifests[1]['body'] = json.dumps(envelope)
        output = self.check_fixture([
            {'match': '/releases?', 'host': 'api.github.com', 'delay': 20, 'body': json.dumps(releases)},
            *manifests,
        ], ok=False)
        self.assertIn('签名校验失败', output)

    def test_api_preview_and_draft_filtering_is_preserved(self):
        releases, manifests, _ = self.release_fixtures(3)
        releases[1]['prerelease'] = True
        releases[2]['draft'] = True
        rules = [{'match': '/releases?', 'host': 'api.github.com', 'delay': 20, 'body': json.dumps(releases)}, *manifests]
        stable = self.check_fixture(rules, preview=False)
        self.assertEqual(stable['result']['release']['sequence'], 1)
        self.assertEqual(stable['result']['channel'], 'stable')
        self.assertFalse(any('/v0.0.2/' in u or '/v0.0.3/' in u for u in stable['calls']))
        preview = self.check_fixture(rules)
        self.assertEqual(preview['result']['release']['sequence'], 2)
        self.assertEqual(preview['result']['channel'], 'preview')
        self.assertFalse(any('/v0.0.3/' in u for u in preview['calls']))

    def test_atom_fallback_retains_legacy_manifest_compatibility(self):
        _, manifests, _ = self.release_fixtures()
        atom = '<feed xmlns="http://www.w3.org/2005/Atom"><entry><link href="https://github.com/Breezecaresses/AstralParty-XingShu/releases/tag/v0.0.1"/></entry></feed>'
        result = self.check_fixture([
            {'match': '/releases.atom', 'host': 'edgeone.gh-proxy.org', 'delay': 20, 'body': atom},
            {'match': '/xingshu-desktop-update.json', 'delay': 10, 'status': 404},
            *manifests,
        ])
        self.assertEqual(result['result']['release']['sequence'], 1)
        self.assertIsNone(result['result']['checkWarning'])
        self.assertTrue(any('/xingshu-desktop-update.json' in u for u in result['calls']))

    def test_invalid_api_response_does_not_win_over_valid_route(self):
        releases, manifests, _ = self.release_fixtures()
        result = self.check_fixture([
            {'match': '/releases?', 'host': 'api.github.com', 'delay': 1, 'body': '<html>proxy error</html>'},
            {'match': '/releases?', 'host': 'edgeone.gh-proxy.org', 'delay': 40, 'body': json.dumps(releases)},
            *manifests,
        ])
        self.assertEqual(result['result']['release']['sequence'], 1)

    def test_invalid_atom_response_never_reports_no_updates(self):
        output = self.check_fixture([
            {'match': '/releases.atom', 'delay': 5, 'body': '<html>not a release feed</html>'},
        ], ok=False)
        self.assertIn('格式无效', output)

    def download_fixture(self, rules, *, ok=True, **config):
        import uuid
        direct = 'https://github.com/Breezecaresses/AstralParty-XingShu/releases/download/v9.8.7/XingShu_Desktop_9.8.7.zip'
        folder = self.root / uuid.uuid4().hex
        folder.mkdir()
        path = folder / 'download.json'
        path.write_text(json.dumps({'rules': rules, 'urls': ['https://edgeone.gh-proxy.org/' + direct,
                        'https://gh-proxy.org/' + direct, direct], **config}), encoding='utf-8')
        return json.loads(self.run_case('download', path, ok=ok))

    def test_future_release_download_selects_fast_mirror_and_cancels_slow_routes(self):
        result = self.download_fixture([
            {'match': '', 'host': 'edgeone.gh-proxy.org', 'delay': 5000, 'body': 'ready'},
            {'match': '', 'host': 'gh-proxy.org', 'delay': 25, 'body': 'ready'},
            {'match': '', 'host': 'github.com', 'delay': 5000, 'body': 'ready'},
        ])
        self.assertEqual(result['host'], 'gh-proxy.org')
        self.assertEqual(result['downloads'], ['gh-proxy.org'])
        self.assertEqual(result['content'], 'complete')
        self.assertGreaterEqual(result['canceled'], 1)
        self.assertLess(result['elapsedMs'], 1500)

    def test_interrupted_download_reselects_remaining_sources(self):
        result = self.download_fixture([
            {'match': '', 'host': 'edgeone.gh-proxy.org', 'delay': 10, 'body': 'ready', 'speed': 10000000},
            {'match': '', 'host': 'gh-proxy.org', 'delay': 50, 'body': 'ready', 'speed': 1000000},
        ], failDownloadHost='edgeone.gh-proxy.org')
        self.assertEqual(result['downloads'], ['edgeone.gh-proxy.org', 'gh-proxy.org'])
        self.assertEqual(result['content'], 'complete')
        self.assertEqual(sum('gh-proxy.org/https:' in u and 'edgeone.' not in u for u in result['probes']), 1)

    def test_download_integrity_failure_is_fatal(self):
        result = self.download_fixture([
            # Keep the chosen mirror deterministic while unrelated builds load the CPU.
            {'match': '', 'host': 'edgeone.gh-proxy.org', 'delay': 10, 'body': 'ready', 'speed': 10000000},
            {'match': '', 'host': 'gh-proxy.org', 'delay': 50, 'body': 'ready', 'speed': 1000000},
        ], integrityFailure=True, ok=False)
        self.assertIn('SHA256', result['error'])
        self.assertEqual(result['downloads'], ['edgeone.gh-proxy.org'])

    def test_download_probe_checks_full_size_and_range(self):
        self.run_case('probe-header', 206, 100000, 'bytes 0-99999/100000', 100000)
        self.run_case('probe-header', 200, 100000, '-', 100000)  # Range ignored, use the first chunk only.
        self.run_case('probe-header', 206, 7, 'bytes 0-6/7', 7)
        self.run_case('probe-header', 206, 100000, 'bytes 0-99999/99999', 100000, ok=False)
        self.run_case('probe-header', 206, 100000, 'bytes 1-100000/100000', 100000, ok=False)
        self.run_case('probe-header', 200, 500, '-', 100000, ok=False)

    def test_source_selection_prefers_sustained_speed_over_first_response(self):
        result = self.download_fixture([
            {'match': '', 'host': 'edgeone.gh-proxy.org', 'delay': 5, 'body': 'ready', 'speed': 55000},
            {'match': '', 'host': 'gh-proxy.org', 'delay': 100, 'body': 'ready', 'speed': 4000000},
        ])
        self.assertEqual(result['downloads'], ['gh-proxy.org'])

    def parallel_fixture(self, *, ok=True, **config):
        import uuid
        folder = self.root / uuid.uuid4().hex
        folder.mkdir()
        payload = (bytes(range(251)) * (8 * 1024 * 1024 // 251 + 1))[:8 * 1024 * 1024]
        (folder / 'payload').write_bytes(payload)
        destination = folder / 'update.zip'
        destination.write_bytes(b'previous verified archive')
        request = folder / 'parallel.json'
        request.write_text(json.dumps({'payload': str(folder / 'payload'), 'destination': str(destination),
                           'hash': hashlib.sha256(payload).hexdigest(), **config}), encoding='utf-8')
        result = json.loads(self.run_case('parallel', request, ok=ok))
        self.assertFalse(list(folder.glob('*.partial-*')), 'Incomplete range assembly leaked')
        return result, destination, payload

    def test_parallel_download_uses_four_workers_and_assembles_exact_ranges(self):
        result, destination, payload = self.parallel_fixture()
        self.assertEqual(result['maxActive'], 4)
        self.assertEqual(destination.read_bytes(), payload)
        calls = sorted(result['calls'], key=lambda c: c['offset'])
        offset = 0
        for call in calls:
            self.assertEqual(call['offset'], offset)
            offset += call['count']
        self.assertEqual(offset, len(payload))

    def test_interrupted_range_retries_only_that_range_on_another_source(self):
        result, destination, payload = self.parallel_fixture(failHost='edgeone.gh-proxy.org')
        self.assertEqual(destination.read_bytes(), payload)
        self.assertTrue(any(c['host'] == 'gh-proxy.org' and c['offset'] == 0 for c in result['calls']))
        self.assertLess(sum(c['count'] for c in result['calls']), 2 * len(payload))

    def test_parallel_integrity_failure_preserves_existing_archive(self):
        result, destination, _ = self.parallel_fixture(tamper=True, ok=False)
        self.assertIn('SHA256', result['error'])
        self.assertEqual(destination.read_bytes(), b'previous verified archive')

    def test_unavailable_range_sources_cancel_workers_and_preserve_existing_archive(self):
        result, destination, _ = self.parallel_fixture(allFail=True, ok=False)
        self.assertLess(result['elapsedMs'], 1500)
        self.assertEqual(destination.read_bytes(), b'previous verified archive')

    def test_parallel_ranges_reject_wrong_offset_total_and_ignored_range(self):
        self.run_case('range-header', 206, 1024, 'bytes 2048-3071/100000', 2048, 1024, 100000)
        self.run_case('range-header', 206, 1024, 'bytes 2048-3071/99999', 2048, 1024, 100000, ok=False)
        self.run_case('range-header', 206, 1024, 'bytes 0-1023/100000', 2048, 1024, 100000, ok=False)
        self.run_case('range-header', 200, 100000, '-', 2048, 1024, 100000, ok=False)

    def test_single_source_transient_reset_retries_only_the_incomplete_range(self):
        result, destination, payload = self.parallel_fixture(failOnce=True, oneSource=True)
        self.assertEqual(destination.read_bytes(), payload)
        self.assertLess(sum(c['count'] for c in result['calls']), 2 * len(payload))
        self.assertEqual(sum(c['offset'] == 0 for c in result['calls']), 2)

    def test_fast_stream_is_not_replaced_by_slower_range_sources(self):
        self.assertEqual(self.run_case('parallel-choice', 20000000, 55000).strip(), 'stream')
        self.assertEqual(self.run_case('parallel-choice', 1000000, 4000000).strip(), 'parallel')

    def test_nsis_external_reinstall_retires_stale_journal_instead_of_downgrading(self):
        current, stage, manifest, backup = self.apply_fixture()
        (current / 'xingshu-hub.exe').write_bytes(b'old installed v1')
        (current / 'uninstall.exe').write_bytes(b'nsis uninstaller v1')
        result = subprocess.run([str(self.exe), 'interrupt', str(current), str(stage), str(manifest),
                                 str(backup), 'installed'], capture_output=True)
        self.assertEqual(result.returncode, 73, result.stdout)
        self.assertTrue((backup.parent / 'pending.bin').is_file())
        # Simulate external NSIS installer reinstalling/repairing over the interrupted update.
        (current / 'xingshu-hub.exe').write_bytes(b'fresh nsis hub v3')
        (current / 'uninstall.exe').write_bytes(b'nsis uninstaller v3')
        self.run_case('recover', current, 'installed')
        self.assertFalse((backup.parent / 'pending.bin').exists())
        self.assertEqual((current / 'xingshu-hub.exe').read_bytes(), b'fresh nsis hub v3')
        self.assertTrue(list(backup.parent.glob('damaged-*')))

    def test_manual_confirm_accepts_atom_unknown_channel_when_signed_hash_matches(self):
        folder, _, staged = self.fixture()
        data = folder / 'release-check-manual.json'
        latest = dict(available=True, release=staged, channel='unknown', checkWarning=None)
        data.write_text(json.dumps(dict(staged=staged, latest=latest)))
        self.run_case('confirm-manual', data, 'stable', 'no', ok=True)
        # Tampered hash is still rejected for manual confirmation.
        bad = dict(available=True, release={**staged, 'desktop': {**staged['desktop'], 'sha256': '0' * 64}},
                   channel='unknown', checkWarning=None)
        data.write_text(json.dumps(dict(staged=staged, latest=bad)))
        self.run_case('confirm-manual', data, 'stable', 'no', ok=False)

    def test_recover_lock_conflict_returns_ready_false_and_exits_quietly(self):
        current, _ = self.interrupted_update('installed')
        holder = subprocess.Popen([str(self.exe), 'hold-lock', str(current)],
                                  stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                  creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            assert holder.stdout is not None and holder.stdout.readline().strip() == b'LOCKED'
            request = json.dumps({'root': str(current), 'installed': True, 'pid': os.getpid()}) + '\n'
            result = subprocess.run([str(self.exe), 'wire-recover'], input=request.encode('utf-8'),
                                    capture_output=True, timeout=10,
                                    creationflags=subprocess.CREATE_NO_WINDOW)
            self.assertEqual(result.returncode, 0, result.stdout.decode('utf-8', 'replace'))
            reply = json.loads(result.stdout.decode('utf-8'))
            self.assertEqual(reply.get('ready'), False)
        finally:
            if holder.stdin:
                holder.stdin.write(b'\n')
                holder.stdin.flush()
            holder.wait(timeout=5)

    def test_untrusted_mirror_redirect_does_not_abort_healthy_official_mirror(self):
        folder, _, _ = self.fixture()
        cfg_ok = folder / 'redir-ok.json'
        dest_ok = folder / 'out-ok.zip'
        cfg_ok.write_text(json.dumps({
            'urls': [
                'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/desktop-releases/v0.2.15/a.zip',
                'https://ghfast.top/https://github.com/Breezecaresses/AstralParty-XingShu/releases/download/v0.2.15/a.zip',
            ],
            'destination': str(dest_ok),
            'rules': [
                {'match': 'a.zip', 'host': 'ghfast.top', 'delay': 5, 'redirectTo': 'https://evil.example/hijack.zip'},
                {'match': 'a.zip', 'host': 'astralparty-xingshu.lanxichaxu.cn', 'delay': 50, 'body': 'ok', 'speed': 5000000},
            ],
        }), encoding='utf-8')
        out_ok = json.loads(self.run_case('download', cfg_ok))
        self.assertEqual(out_ok['host'], 'astralparty-xingshu.lanxichaxu.cn')
        self.assertEqual(out_ok['content'], 'complete')

        # When ALL candidates redirect to untrusted hosts, the download MUST still fail with the trusted-host error.
        cfg_bad = folder / 'redir-bad.json'
        dest_bad = folder / 'out-bad.zip'
        cfg_bad.write_text(json.dumps({
            'urls': [
                'https://ghfast.top/https://github.com/Breezecaresses/AstralParty-XingShu/releases/download/v0.2.15/a.zip',
            ],
            'destination': str(dest_bad),
            'rules': [
                {'match': 'a.zip', 'host': 'ghfast.top', 'delay': 5, 'redirectTo': 'https://evil.example/hijack.zip'},
            ],
        }), encoding='utf-8')
        out_bad = json.loads(self.run_case('download', cfg_bad, ok=False))
        self.assertIn('受信任的官方或国内加速服务', out_bad['error'])


if __name__ == '__main__':
    unittest.main(verbosity=2)
