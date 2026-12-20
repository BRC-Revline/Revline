using System;
using System.IO;
using System.Text;

namespace Revline.Music
{
    internal struct WaveLoopInfo
    {
        internal int StartSample;
        internal int EndSample;
    }

    internal static class WaveLoopReader
    {
        internal static bool TryRead(string path, out WaveLoopInfo loop)
        {
            loop = default;

            try
            {
                using (FileStream stream = File.OpenRead(path))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.ASCII))
                {
                    if (ReadFourCC(reader) != "RIFF")
                    {
                        return false;
                    }

                    reader.ReadUInt32();
                    if (ReadFourCC(reader) != "WAVE")
                    {
                        return false;
                    }

                    while (stream.Position + 8 <= stream.Length)
                    {
                        string chunkId = ReadFourCC(reader);
                        uint chunkSize = reader.ReadUInt32();
                        long nextChunk = stream.Position + chunkSize + (chunkSize & 1);

                        if (chunkId == "smpl" && chunkSize >= 60)
                        {
                            reader.ReadBytes(28);
                            uint loopCount = reader.ReadUInt32();
                            reader.ReadUInt32();

                            if (loopCount == 0)
                            {
                                return false;
                            }

                            reader.ReadUInt32();
                            reader.ReadUInt32();
                            uint start = reader.ReadUInt32();
                            uint endInclusive = reader.ReadUInt32();

                            if (start > int.MaxValue || endInclusive >= int.MaxValue || endInclusive < start)
                            {
                                return false;
                            }

                            loop = new WaveLoopInfo
                            {
                                StartSample = (int)start,
                                EndSample = (int)endInclusive + 1
                            };
                            return true;
                        }

                        stream.Position = Math.Min(nextChunk, stream.Length);
                    }
                }
            }
            catch (Exception exception)
            {
                Plugin.LogSource.LogWarning($"Could not read WAV loop metadata from '{path}': {exception.Message}");
            }

            return false;
        }

        private static string ReadFourCC(BinaryReader reader)
        {
            return Encoding.ASCII.GetString(reader.ReadBytes(4));
        }
    }
}
