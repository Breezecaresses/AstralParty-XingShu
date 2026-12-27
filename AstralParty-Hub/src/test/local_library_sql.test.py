"""Exercise the actual Rust SQL on a synthetic, in-memory game library."""
from pathlib import Path
import re
import sqlite3

src = Path(__file__).resolve().parents[2] / "src-tauri" / "src"
store = (src / "game_library.rs").read_text(encoding="utf-8")
queries = (src / "game_library" / "read.rs").read_text(encoding="utf-8")


def sql(name):
    return re.search(rf'const {name}: &str = "([^"]+)"', queries).group(1)


uri = "file:synthetic-library?mode=memory&cache=shared"
db = sqlite3.connect(uri, uri=True)
db.executescript(re.search(r'execute_batch\("(CREATE TABLE IF NOT EXISTS game_library_accounts[^"]+)"', store).group(1))
db.executescript(sql("TRACK_HISTORY"))
directory, matches = sql("DIRECTORY"), sql("MATCHES")
flags = sql("DETAIL_FLAGS")
probe = sql("NEEDS_TIME_MERGE")
mixed_matches = sql("MIXED_KEYS") + " " + sql("MIXED_MATCHES")
mixed_flags = sql("MIXED_KEYS") + " " + sql("MIXED_DETAIL_FLAGS")
steam, tap, alt = ("STEAM_CN", 42), ("TAPTAP", 42), ("STEAM_CN", 55)

for owner, count in [(steam, 1201), (tap, 1000), (alt, 30)]:
    db.execute("INSERT INTO game_library_accounts VALUES(?,?, 'MAIN', '2026', '{}')", owner)
    db.execute("INSERT INTO game_library_profile_revisions VALUES(?,?,1)", owner)
    db.executemany("INSERT INTO game_library_matches VALUES(?,?,?,?,?)",
                   [(*owner, f"key-{i:04}", i // 2, f"row-{i:04}") for i in range(count)])
db.commit()


def versions(player=None):
    external = db.execute("PRAGMA main.data_version").fetchone()[0]
    return {tuple(row[:2]): ((external, row[4]), (external, row[5], row[6]))
            for row in db.execute(directory, (player,))}


def history_sql(owner, flags_only=False):
    if db.execute(probe, owner).fetchone()[0]:
        return mixed_flags if flags_only else mixed_matches
    return flags if flags_only else matches


def changes(before):
    return {key: db.execute(history_sql(key), key).fetchall()
            for key, value in versions().items() if before.get(key, (0, 0))[1] != value[1]}


def detail_only(before):
    return {key: db.execute(history_sql(key, True), key).fetchone()[0]
            for key, value in versions().items() if key in before
            and before[key][1][:2] == value[1][:2] and before[key][1] != value[1]}


all_accounts = versions()
assert set(versions(42)) == {steam, tap}
assert not versions(23)
first = changes({})
assert list(map(len, (first[steam], first[tap], first[alt]))) == [1000, 1000, 30]
assert first[steam][0] == ("row-1200", 0)
assert first[steam][1:3] == [("row-1199", 0), ("row-1198", 0)]
assert not changes(all_accounts)
db.execute("UPDATE game_library_profile_revisions SET revision=revision+1 WHERE platform=? AND player_id=?", steam)
assert versions()[steam][0][1] == all_accounts[steam][0][1] + 1
assert not changes(all_accounts), "inventory alone must not trigger history reads"
db.execute("INSERT INTO game_library_match_details VALUES(?,?,'key-0029','{}')", alt)
with_detail = changes(all_accounts)
assert list(with_detail) == [alt] and with_detail[alt][0] == ("row-0029", 1)
assert detail_only(all_accounts) == {alt: "1" + "0" * 29}
db.commit()

after = versions()
db.execute("DELETE FROM game_library_match_details")
assert changes(after)[alt][0] == ("row-0029", 0)
assert detail_only(after) == {alt: "0" * 30}
db.rollback()
assert not changes(after)
for i in [0, 200, 201, 202, 1198, 1200]:
    db.execute("INSERT INTO game_library_match_details VALUES(?,?,?,'{}')", (*steam, f"key-{i:04}"))
bits = detail_only(after)[steam]
assert len(bits) == 1000 and bits.count("1") == 4
assert bits == "".join(str(row[1]) for row in db.execute(matches, steam))
plan = list(db.execute("EXPLAIN QUERY PLAN " + flags, steam))
assert sum("COVERING INDEX" in row[3] for row in plan) >= 2, plan
assert not any("TEMP B-TREE" in row[3] for row in plan), plan
db.execute("UPDATE game_library_matches SET played_at=0 WHERE record_key='key-1200'")
assert not detail_only(after), "a different sort order requires full records"
db.rollback()
save = """INSERT INTO game_library_matches VALUES(?,?,'key-0999',499,?)
          ON CONFLICT(platform,player_id,record_key) DO UPDATE SET record=excluded.record"""
db.execute(save, (*tap, "row-0999"))
assert not changes(after)
db.execute(save, (*tap, "new"))
assert list(changes(after)) == [tap] and changes(after)[tap][0] == ("new", 0)
db.execute("DELETE FROM game_library_matches WHERE platform=? AND player_id=?", tap)
assert changes(after) == {tap: []}
assert db.execute(flags, tap).fetchone()[0] == ""
plan = list(db.execute("EXPLAIN QUERY PLAN " + matches, steam))
assert any("game_library_profile_pages" in row[3] for row in plan), plan
assert not any("TEMP B-TREE" in row[3] for row in plan), plan
db.rollback()
assert not changes(after)

# TEMP triggers only see writes on this connection. The real database may
# also be updated through another connection. Its commit must invalidate us.
writer = sqlite3.connect(uri, uri=True)
writer.execute(save, (*tap, "elsewhere"))
writer.commit()
writer.close()
external_change = changes(after)
assert set(external_change) == {steam, tap, alt}
assert not detail_only(after)
assert external_change[tap][0] == ("elsewhere", 0)
assert not changes(versions())

# Model the optional firstOf read over actual directory and history queries.
# The international account is newer but must not take precedence. At equal
# times the directory order decides, not the order of the requested channels.
global_key = ("STEAM_GLOBAL", 42)
db.execute("INSERT INTO game_library_accounts VALUES(?,?, 'MAIN', '2029', '{}')", global_key)
db.executemany("INSERT INTO game_library_matches VALUES(?,?,?,?,?)",
               [(*global_key, str(i), i, "unrelated") for i in range(1000)])


def home(allowed=None):
    results = {}
    for row in db.execute(directory, (42,)):
        if allowed is not None and row[0] not in allowed:
            continue
        key = tuple(row[:2])
        results[key] = db.execute(history_sql(key), key).fetchall()
        if allowed is not None:
            break
    return results


prior = home()
cn = [tap[0], steam[0]]
assert list(prior) == [global_key, steam, tap]
assert sum(map(len, prior.values())) == 3000
assert home(cn) == {steam: prior[steam]}
db.execute("UPDATE game_library_accounts SET observed_at='2027' WHERE platform=? AND player_id=?", tap)
assert home(cn) == {tap: prior[tap]}
assert not home([])

# A newer seconds row must survive the 1000-row cap even with a full older
# millisecond history. Compare both projections with a stable full sort.
mixed = ("TAPTAP", 56)
db.execute("INSERT INTO game_library_accounts VALUES(?,?, 'MAIN', '2027', '{}')", mixed)


def insert_times(times, owner=mixed):
    db.executemany("INSERT INTO game_library_matches VALUES(?,?,?,?,?)",
                   [(*owner, f"{t}:{hero}:1", t, f"{t}:{hero}:1") for t, hero in times])


def check_history(owner=mixed):
    rows = db.execute("SELECT played_at, record_key FROM game_library_matches WHERE platform=? AND player_id=?", owner)
    ordered = sorted(rows, key=lambda x: (x[0] * 1000 if x[0] < 10**12 else x[0], *x), reverse=True)[:1000]
    available = {r[0] for r in db.execute(
        "SELECT record_key FROM game_library_match_details WHERE platform=? AND player_id=?", owner)}
    expected = [(key, int(key in available)) for _, key in ordered]
    actual = db.execute(history_sql(owner), owner).fetchall()
    bits = db.execute(history_sql(owner, True), owner).fetchone()[0]
    assert actual == expected and bits == "".join(str(r[1]) for r in expected), (actual[:3], bits[:3], expected[:3])
    return actual


base = 1_700_000_000
assert history_sql(mixed) == matches
insert_times([((base - i) * 1000, 101) for i in range(1200)])
assert history_sql(mixed) == matches
check_history()
insert_times([(base - 1200 - i, 101) for i in range(1200)])
assert history_sql(mixed) == matches and history_sql(mixed, True) == flags, "all millisecond rows are newer"
check_history()
db.execute("DELETE FROM game_library_matches WHERE platform=? AND player_id=? AND played_at<1000000000000", mixed)
insert_times([(base + 1, 101)])
newest = f"{base + 1}:101:1"
db.execute("INSERT INTO game_library_match_details VALUES(?,?,?,'{}')", (*mixed, newest))
assert check_history()[0] == (newest, 1)
insert_times([(base - i, 101) for i in range(1200)] + [(base, 102)])
assert history_sql(mixed) == mixed_matches and history_sql(mixed, True) == mixed_flags
for statement in [probe, mixed_matches, mixed_flags]:
    steps = [r[3] for r in db.execute("EXPLAIN QUERY PLAN " + statement, mixed)]
    seeks = [step for step in steps if "SEARCH game_library_matches USING COVERING INDEX game_library_profile_pages" in step]
    assert len(seeks) == 2 and all("played_at" in step for step in seeks), steps
    if statement == probe:
        assert not any("TEMP B-TREE" in step for step in steps), steps
    else:
        assert sum("SEARCH d USING COVERING INDEX" in step for step in steps) == 1, steps
        assert any("SEARCH m USING INTEGER PRIMARY KEY" in step for step in steps) == (statement == mixed_matches), steps
ordered = check_history()
assert [key for key, _ in ordered[1:4]] == [f"{base * 1000}:101:1", f"{base}:102:1", f"{base}:101:1"]
before = versions()
for i in [1, 3, 900, 999]:
    db.execute("INSERT INTO game_library_match_details VALUES(?,?,?,'{}')", (*mixed, ordered[i][0]))
bits = detail_only(before)[mixed]
assert bits == "".join(str(r[1]) for r in check_history())
assert bits.count("1") == 5

# These accounts share one identifier each with the interleaved account.
# An exact tie retains the original millisecond-first order on the fast path.
for owner in [("STEAM_CN", 56), ("TAPTAP", 57)]:
    db.execute("INSERT INTO game_library_accounts VALUES(?,?, 'MAIN', '2027', '{}')", owner)
    insert_times([(base, 101), (base * 1000, 101), (base * 1000 + 999, 101)], owner)
    db.execute("INSERT INTO game_library_match_details VALUES(?,?,?,'{}')", (*owner, f"{base}:101:1"))
    assert history_sql(owner) == matches and history_sql(owner, True) == flags
    assert check_history(owner)[-1] == (f"{base}:101:1", 1)
    db.execute("DELETE FROM game_library_matches WHERE platform=? AND player_id=? AND played_at=?", (*owner, base * 1000))
    assert history_sql(owner) == matches
    check_history(owner)
    # Shift the seconds row one second forward. It now leads by exactly 1 ms.
    before = versions()
    db.execute("UPDATE game_library_matches SET played_at=? WHERE platform=? AND player_id=? AND played_at=?",
               (base + 1, *owner, base))
    assert history_sql(owner) == mixed_matches and history_sql(owner, True) == mixed_flags
    assert not detail_only(before)
    assert changes(before)[owner] == check_history(owner)
    db.execute("DELETE FROM game_library_matches WHERE platform=? AND player_id=? AND played_at=?", (*owner, base + 1))
    assert history_sql(owner) == matches
    check_history(owner)

before = versions()
db.execute("DELETE FROM game_library_matches WHERE platform=? AND player_id=? AND record_key=?", (*mixed, newest))
assert not detail_only(before), "deleting a row invalidates the order token"
assert changes(before)[mixed] == check_history()
db.execute("DELETE FROM game_library_matches WHERE platform=? AND player_id=? AND played_at>=1000000000000", mixed)
assert history_sql(mixed) == matches and history_sql(mixed, True) == flags
check_history()
db.close()
print(f"PASS SQLite {sqlite3.sqlite_version}: idle/inventory 0, flags, indexed unit transitions, home 3000 -> 1000, mixed 2402 -> 1000")
