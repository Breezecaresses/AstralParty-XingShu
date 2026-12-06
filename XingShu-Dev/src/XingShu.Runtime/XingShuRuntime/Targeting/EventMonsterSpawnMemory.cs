using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Lightweight, dependency-free persistent memory for live-observed PVE event monster spawns.
    /// Stores per (mapId, sceneName, eventId) total observation runs and per-(monsterId, nodeId) hit counts
    /// so server-side LandUnits events automatically learn exact fixed spawn positions on first encounter.
    /// </summary>
    internal sealed class EventMonsterSpawnMemory
    {
        private sealed class Bucket
        {
            public int TotalRuns;
            public readonly Dictionary<long, int> PairHits = new Dictionary<long, int>();
        }

        private const string HeaderLine = "#xingshu-event-spawn-memory-v1";
        private readonly Dictionary<string, Bucket> _buckets = new Dictionary<string, Bucket>(StringComparer.Ordinal);
        private readonly object _sync = new object();
        private string _filePath;

        internal int BucketCount
        {
            get { lock (_sync) return _buckets.Count; }
        }

        internal static string MakeKey(int mapId, string sceneName, int eventId)
        {
            string cleanScene = SanitizeScene(sceneName);
            return mapId.ToString(CultureInfo.InvariantCulture) + "|" + cleanScene + "|" + eventId.ToString(CultureInfo.InvariantCulture);
        }

        private static string SanitizeScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return "default";
            var sb = new StringBuilder(sceneName.Length);
            for (int i = 0; i < sceneName.Length; i++)
            {
                char c = sceneName[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                {
                    sb.Append(c);
                }
            }
            return sb.Length > 0 ? sb.ToString() : "default";
        }

        private static long PackPair(int monsterId, int nodeId)
        {
            return ((long)monsterId << 32) | (uint)nodeId;
        }

        private static void UnpackPair(long packed, out int monsterId, out int nodeId)
        {
            monsterId = (int)(packed >> 32);
            nodeId = (int)(packed & 0xFFFFFFFFL);
        }

        internal void AttachPath(string filePath)
        {
            lock (_sync)
            {
                _filePath = filePath;
                _buckets.Clear();
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
                try
                {
                    ParseLines(File.ReadAllLines(filePath, Encoding.UTF8));
                }
                catch
                {
                    _buckets.Clear();
                }
            }
        }

        internal void LoadFromText(string text)
        {
            lock (_sync)
            {
                _buckets.Clear();
                if (string.IsNullOrEmpty(text)) return;
                ParseLines(text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
            }
        }

        internal string SerializeToText()
        {
            lock (_sync)
            {
                var sb = new StringBuilder();
                sb.AppendLine(HeaderLine);
                var keys = new List<string>(_buckets.Keys);
                keys.Sort(StringComparer.Ordinal);
                for (int i = 0; i < keys.Count; i++)
                {
                    string key = keys[i];
                    Bucket bucket = _buckets[key];
                    if (bucket.TotalRuns <= 0 || bucket.PairHits.Count == 0) continue;
                    sb.Append(key).Append('\t').Append(bucket.TotalRuns.ToString(CultureInfo.InvariantCulture)).Append('\t');
                    var pairs = new List<KeyValuePair<long, int>>(bucket.PairHits);
                    pairs.Sort((a, b) => a.Key.CompareTo(b.Key));
                    for (int j = 0; j < pairs.Count; j++)
                    {
                        if (j > 0) sb.Append(',');
                        int monsterId, nodeId;
                        UnpackPair(pairs[j].Key, out monsterId, out nodeId);
                        sb.Append(monsterId.ToString(CultureInfo.InvariantCulture))
                          .Append('@')
                          .Append(nodeId.ToString(CultureInfo.InvariantCulture))
                          .Append(':')
                          .Append(pairs[j].Value.ToString(CultureInfo.InvariantCulture));
                    }
                    sb.AppendLine();
                }
                return sb.ToString();
            }
        }

        private void ParseLines(string[] lines)
        {
            if (lines == null) return;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line) || line[0] == '#') continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 3) continue;
                string key = parts[0].Trim();
                int runs;
                if (string.IsNullOrEmpty(key) || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out runs) || runs <= 0)
                {
                    continue;
                }
                var bucket = new Bucket { TotalRuns = Math.Min(runs, 500) };
                string[] items = parts[2].Split(',');
                for (int j = 0; j < items.Length; j++)
                {
                    string item = items[j].Trim();
                    int at = item.IndexOf('@');
                    int colon = item.IndexOf(':');
                    if (at <= 0 || colon <= at + 1 || colon >= item.Length - 1) continue;
                    int monsterId, nodeId, hits;
                    if (!int.TryParse(item.Substring(0, at), NumberStyles.Integer, CultureInfo.InvariantCulture, out monsterId)) continue;
                    if (!int.TryParse(item.Substring(at + 1, colon - at - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out nodeId)) continue;
                    if (!int.TryParse(item.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out hits)) continue;
                    if (monsterId <= 0 || nodeId < 0 || hits <= 0) continue;
                    bucket.PairHits[PackPair(monsterId, nodeId)] = Math.Min(hits, bucket.TotalRuns);
                }
                if (bucket.PairHits.Count > 0)
                {
                    _buckets[key] = bucket;
                }
            }
        }

        /// <summary>
        /// Record a single completed event trigger's observed (monsterId, nodeId) spawns.
        /// Deduplicates identical (monsterId, nodeId) pairs within the same run so TotalRuns and ObservedHits stay aligned.
        /// </summary>
        internal bool RecordRun(int mapId, string sceneName, int eventId, IReadOnlyList<KeyValuePair<int, int>> spawns)
        {
            if (mapId <= 0 || eventId <= 0 || spawns == null || spawns.Count == 0) return false;
            var uniquePairs = new HashSet<long>();
            for (int i = 0; i < spawns.Count; i++)
            {
                int monId = spawns[i].Key;
                int nodeId = spawns[i].Value;
                if (monId > 0 && nodeId >= 0)
                {
                    uniquePairs.Add(PackPair(monId, nodeId));
                }
            }
            if (uniquePairs.Count == 0) return false;

            string key = MakeKey(mapId, sceneName, eventId);
            lock (_sync)
            {
                Bucket bucket;
                if (!_buckets.TryGetValue(key, out bucket))
                {
                    bucket = new Bucket();
                    _buckets[key] = bucket;
                }
                if (bucket.TotalRuns < 500)
                {
                    bucket.TotalRuns++;
                    foreach (long packed in uniquePairs)
                    {
                        int cur;
                        bucket.PairHits.TryGetValue(packed, out cur);
                        bucket.PairHits[packed] = Math.Min(cur + 1, bucket.TotalRuns);
                    }
                }
                SaveLocked();
            }
            return true;
        }

        internal List<EventSpawnObservation> Lookup(int mapId, string sceneName, int eventId)
        {
            var list = new List<EventSpawnObservation>();
            if (mapId <= 0 || eventId <= 0) return list;
            string key = MakeKey(mapId, sceneName, eventId);
            lock (_sync)
            {
                Bucket bucket;
                if (!_buckets.TryGetValue(key, out bucket) || bucket.TotalRuns <= 0) return list;
                foreach (var kv in bucket.PairHits)
                {
                    int monsterId, nodeId;
                    UnpackPair(kv.Key, out monsterId, out nodeId);
                    list.Add(new EventSpawnObservation
                    {
                        MonsterId = monsterId,
                        NodeId = nodeId,
                        ObservedHits = kv.Value,
                        TotalRuns = bucket.TotalRuns,
                    });
                }
            }
            list.Sort((a, b) =>
            {
                int cmp = b.ObservedHits.CompareTo(a.ObservedHits);
                if (cmp != 0) return cmp;
                cmp = a.NodeId.CompareTo(b.NodeId);
                return cmp != 0 ? cmp : a.MonsterId.CompareTo(b.MonsterId);
            });
            return list;
        }

        internal void ClearAll()
        {
            lock (_sync)
            {
                _buckets.Clear();
                if (!string.IsNullOrEmpty(_filePath))
                {
                    try { if (File.Exists(_filePath)) File.Delete(_filePath); } catch { }
                }
            }
        }

        private void SaveLocked()
        {
            if (string.IsNullOrEmpty(_filePath)) return;
            try
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string tmp = _filePath + ".tmp";
                File.WriteAllText(tmp, SerializeToText(), new UTF8Encoding(false));
                if (File.Exists(_filePath)) File.Delete(_filePath);
                File.Move(tmp, _filePath);
            }
            catch
            {
                // Non-fatal: keep in-memory observations active for the current session.
            }
        }
    }
}
