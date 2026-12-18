using System;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Tracks HybridCLR dynamic <c>Assembly.Load(byte[])</c> slot usage across the current game session.
    /// Because IL2CPP/HybridCLR cannot unload loaded dynamic assemblies, exceeding the runtime's
    /// 4-tier physical image bucket capacities ({3, 16, 64, 255}) causes native crashes.
    /// Keeping each tier at or below half physical capacity ({1, 8, 32, 127}, total 168/169) guarantees
    /// safe in-game hot-reloading and hot-swapping without risking native overflow.
    /// </summary>
    public sealed class XingShuAssemblyLoadBudget
    {
        private static readonly int[] PhysicalCapacities = { 3, 16, 64, 255 };
        private static readonly int[] SafeHalfCapacities = { 1, 8, 32, 127 };

        public const int RecommendedSessionLimit = 168;

        private readonly object _gate = new object();
        private readonly int[] _buckets = new int[4];
        private int _totalLoads;
        private readonly int _maxLoads;

        public XingShuAssemblyLoadBudget(int maxLoads = RecommendedSessionLimit)
        {
            _maxLoads = maxLoads > 0 ? Math.Min(maxLoads, RecommendedSessionLimit) : RecommendedSessionLimit;
        }

        public int UsedCount
        {
            get { lock (_gate) return _totalLoads; }
        }

        public int MaxCount => _maxLoads;

        public bool TryReserve(string assemblyIdentity, int byteLength, out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrEmpty(assemblyIdentity))
            {
                errorMessage = "程序集标识为空，已阻止动态加载。";
                return false;
            }
            if (byteLength <= 0)
            {
                errorMessage = "程序集字节流无效。";
                return false;
            }

            lock (_gate)
            {
                if (_totalLoads >= _maxLoads)
                {
                    errorMessage = $"本局动态热载槽位已达安全上限 ({_totalLoads}/{_maxLoads})，请重启游戏后再加载新版本插件。";
                    return false;
                }

                int bucket = PredictBucket(byteLength, _buckets);
                if (bucket < 0 || _buckets[bucket] >= SafeHalfCapacities[bucket])
                {
                    errorMessage = $"HybridCLR 内存分桶安全水位已满 ({assemblyIdentity})，请重启游戏后生效。";
                    return false;
                }

                _buckets[bucket]++;
                _totalLoads++;
                return true;
            }
        }

        public static int PredictBucket(int byteLength, int[] usedBuckets)
        {
            if (byteLength < 0) return -1;
            if (usedBuckets == null || usedBuckets.Length != 4) return -1;

            long scaled = (long)byteLength * 4L;
            int bucket;
            if (scaled <= 4194303L) bucket = 3;
            else if (scaled <= 16777215L) bucket = 2;
            else if (scaled <= 67108863L) bucket = 1;
            else if (scaled <= 268435455L) bucket = 0;
            else return -1;

            while (bucket >= 0 && usedBuckets[bucket] >= PhysicalCapacities[bucket])
            {
                bucket--;
            }
            return bucket;
        }
    }
}
