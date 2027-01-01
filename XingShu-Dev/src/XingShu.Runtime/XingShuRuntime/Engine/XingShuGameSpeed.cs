using System;
using System.Collections.Generic;

namespace XingShuRuntime.Engine
{
    /// <summary>For plugins: what the speed-up of the game leaves alone.</summary>
    public static class XingShuGameSpeed
    {
        private static readonly Dictionary<string, int> Kept = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>
        /// Keeps a video of the game at its own pace while everything else is faster, for example because it goes along
        /// with sound of the plugin. Call it on the main thread, and dispose of the result when the plugin is unloaded.
        /// </summary>
        /// <param name="videoKey">The key the game plays the video with, as CriManaMovieControllerForGGraph.CurrentVideoKey has it.</param>
        public static IDisposable KeepVideoPace(string videoKey)
        {
            if (string.IsNullOrEmpty(videoKey)) throw new ArgumentException("A video key is needed.", nameof(videoKey));
            Kept[videoKey] = Kept.TryGetValue(videoKey, out int times) ? times + 1 : 1;
            return new Hold(videoKey);
        }

        internal static bool KeepsPace(string videoKey) => Kept.Count > 0 && videoKey != null && Kept.ContainsKey(videoKey);

        // Two plugins may want the same video kept.
        private sealed class Hold : IDisposable
        {
            private string _key;

            internal Hold(string key) => _key = key;

            public void Dispose()
            {
                string key = _key;
                _key = null;
                if (key == null || !Kept.TryGetValue(key, out int times)) return;
                if (times > 1) Kept[key] = times - 1;
                else Kept.Remove(key);
            }
        }
    }
}
