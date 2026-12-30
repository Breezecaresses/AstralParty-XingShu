using System;

namespace XingShuRuntime.SkinEngine
{
    public sealed class SkinPcmAudio
    {
        public int SampleRate;
        public int Channels;
        public int BitsPerSample;
        public byte[] Pcm16Bytes; // Always normalized to signed 16-bit little-endian PCM
        public float DurationSeconds;
    }

    /// <summary>
    /// Pure C# RIFF/WAVE decoder supporting PCM (8/16/24/32-bit) and IEEE Float (32-bit),
    /// walking arbitrary metadata chunks safely and normalizing to 16-bit signed PCM.
    /// </summary>
    public static class SkinWavDecoder
    {
        public const int MaxWavFileBytes = 32 * 1024 * 1024;

        public static bool TryDecode(byte[] data, out SkinPcmAudio result, out string error)
        {
            result = null;
            error = string.Empty;
            if (data == null || data.Length < 44)
            {
                error = "WAV 数据过短";
                return false;
            }
            if (data.Length > MaxWavFileBytes)
            {
                error = "WAV 超过 32MB 安全上限";
                return false;
            }

            if (data[0] != 'R' || data[1] != 'I' || data[2] != 'F' || data[3] != 'F'
                || data[8] != 'W' || data[9] != 'A' || data[10] != 'V' || data[11] != 'E')
            {
                error = "非标准 RIFF/WAVE 文件头";
                return false;
            }

            int audioFormat = 0;
            int channels = 0;
            int sampleRate = 0;
            int bitsPerSample = 0;
            int dataOffset = -1;
            int dataSize = 0;

            int pos = 12;
            while (pos + 8 <= data.Length)
            {
                int chunkSize = ReadInt32LE(data, pos + 4);
                if (chunkSize < 0 || pos + 8L + chunkSize > data.Length)
                {
                    // Clamp truncated final data chunk safely if it's the data chunk
                    if (IsTag(data, pos, 'd', 'a', 't', 'a'))
                    {
                        chunkSize = Math.Max(0, data.Length - (pos + 8));
                    }
                    else
                    {
                        break;
                    }
                }

                if (IsTag(data, pos, 'f', 'm', 't', ' ') && chunkSize >= 16)
                {
                    audioFormat = ReadUInt16LE(data, pos + 8);
                    channels = ReadUInt16LE(data, pos + 10);
                    sampleRate = ReadInt32LE(data, pos + 12);
                    bitsPerSample = ReadUInt16LE(data, pos + 22);
                }
                else if (IsTag(data, pos, 'd', 'a', 't', 'a'))
                {
                    dataOffset = pos + 8;
                    dataSize = chunkSize;
                    break;
                }

                pos += 8 + chunkSize + (chunkSize & 1);
            }

            if (dataOffset < 0 || dataSize <= 0)
            {
                error = "WAV 缺少有效 data 区块";
                return false;
            }
            if (channels < 1 || channels > 2 || sampleRate < 8000 || sampleRate > 192000)
            {
                error = $"不支持的声道或采样率: ch={channels}, sr={sampleRate}";
                return false;
            }

            byte[] pcm16;
            if (audioFormat == 1 && bitsPerSample == 16)
            {
                int validLen = dataSize & ~1;
                pcm16 = new byte[validLen];
                Buffer.BlockCopy(data, dataOffset, pcm16, 0, validLen);
            }
            else if (audioFormat == 1 && bitsPerSample == 8)
            {
                pcm16 = new byte[dataSize * 2];
                for (int i = 0; i < dataSize; i++)
                {
                    short sample = (short)((data[dataOffset + i] - 128) << 8);
                    pcm16[i * 2] = (byte)(sample & 0xFF);
                    pcm16[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
                }
            }
            else if (audioFormat == 1 && bitsPerSample == 24)
            {
                int sampleCount = dataSize / 3;
                pcm16 = new byte[sampleCount * 2];
                for (int i = 0; i < sampleCount; i++)
                {
                    int src = dataOffset + i * 3;
                    pcm16[i * 2] = data[src + 1];
                    pcm16[i * 2 + 1] = data[src + 2];
                }
            }
            else if (audioFormat == 3 && bitsPerSample == 32)
            {
                int sampleCount = dataSize / 4;
                pcm16 = new byte[sampleCount * 2];
                for (int i = 0; i < sampleCount; i++)
                {
                    float f = BitConverter.ToSingle(data, dataOffset + i * 4);
                    if (f > 1f) f = 1f;
                    else if (f < -1f) f = -1f;
                    short s = (short)(f * 32767f);
                    pcm16[i * 2] = (byte)(s & 0xFF);
                    pcm16[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
                }
            }
            else
            {
                error = $"不支持的 WAV 编码: format={audioFormat}, bits={bitsPerSample}";
                return false;
            }

            int totalFrames = pcm16.Length / (channels * 2);
            result = new SkinPcmAudio
            {
                SampleRate = sampleRate,
                Channels = channels,
                BitsPerSample = 16,
                Pcm16Bytes = pcm16,
                DurationSeconds = totalFrames / (float)sampleRate,
            };
            return true;
        }

        public static byte[] ScalePcm16Volume(byte[] pcm16, float volume)
        {
            if (pcm16 == null || pcm16.Length == 0) return Array.Empty<byte>();
            if (Math.Abs(volume - 1f) < 0.01f)
            {
                var copy = new byte[pcm16.Length];
                Buffer.BlockCopy(pcm16, 0, copy, 0, pcm16.Length);
                return copy;
            }
            float clamped = volume < 0f ? 0f : (volume > 2f ? 2f : volume);
            var scaled = new byte[pcm16.Length];
            int samples = pcm16.Length / 2;
            for (int i = 0; i < samples; i++)
            {
                short s = (short)(pcm16[i * 2] | (pcm16[i * 2 + 1] << 8));
                int v = (int)Math.Round(s * clamped);
                if (v > 32767) v = 32767;
                else if (v < -32768) v = -32768;
                scaled[i * 2] = (byte)(v & 0xFF);
                scaled[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
            }
            return scaled;
        }

        private static bool IsTag(byte[] d, int offset, char a, char b, char c, char e) =>
            d[offset] == a && d[offset + 1] == b && d[offset + 2] == c && d[offset + 3] == e;

        private static int ReadUInt16LE(byte[] d, int o) => d[o] | (d[o + 1] << 8);

        private static int ReadInt32LE(byte[] d, int o) =>
            d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24);
    }
}
