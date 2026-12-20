using System;
using System.IO;
using System.Text;

namespace Revline.Music
{
    internal static class OggLoopReader
    {
        private const int MaximumCommentPacketBytes = 16 * 1024 * 1024;

        internal static bool IsOgg(string path)
        {
            return string.Equals(Path.GetExtension(path), ".ogg", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool TryRead(string path, out WaveLoopInfo loop)
        {
            loop = default;

            try
            {
                using (FileStream stream = File.OpenRead(path))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.ASCII))
                {
                    byte[] packet = ReadCommentPacket(stream, reader);
                    if (packet == null || packet.Length < 7 || packet[0] != 3 || Encoding.ASCII.GetString(packet, 1, 6) != "vorbis")
                    {
                        return false;
                    }

                    long start = -1;
                    long end = -1;
                    int position = 7;
                    if (!TryReadUInt32(packet, ref position, out uint vendorLength) || !Skip(packet, ref position, vendorLength))
                    {
                        return false;
                    }

                    if (!TryReadUInt32(packet, ref position, out uint commentCount))
                    {
                        return false;
                    }

                    for (uint index = 0; index < commentCount; index++)
                    {
                        if (!TryReadUInt32(packet, ref position, out uint commentLength) || commentLength > packet.Length - position)
                        {
                            break;
                        }

                        string comment = Encoding.UTF8.GetString(packet, position, (int)commentLength);
                        position += (int)commentLength;
                        int separator = comment.IndexOf('=');
                        if (separator <= 0)
                        {
                            continue;
                        }

                        string key = comment.Substring(0, separator).Trim();
                        if (!long.TryParse(comment.Substring(separator + 1).Trim(), out long value))
                        {
                            continue;
                        }

                        if (string.Equals(key, "LOOPSTART", StringComparison.OrdinalIgnoreCase))
                        {
                            start = value;
                        }
                        else if (string.Equals(key, "LOOPEND", StringComparison.OrdinalIgnoreCase))
                        {
                            end = value;
                        }
                    }

                    if (start < 0 || end <= start || end > int.MaxValue)
                    {
                        return false;
                    }

                    loop = new WaveLoopInfo
                    {
                        StartSample = (int)start,
                        EndSample = (int)end
                    };
                    return true;
                }
            }
            catch (Exception exception)
            {
                Plugin.LogSource.LogWarning($"Could not read OGG loop metadata from '{path}': {exception.Message}");
            }

            return false;
        }

        internal static bool TryReadSampleCount(string path, out int sampleCount)
        {
            sampleCount = 0;

            try
            {
                using (FileStream stream = File.OpenRead(path))
                {
                    int length = (int)Math.Min(stream.Length, 65536);
                    stream.Position = stream.Length - length;
                    byte[] data = new byte[length];
                    if (stream.Read(data, 0, length) != length)
                    {
                        return false;
                    }

                    for (int index = length - 27; index >= 0; index--)
                    {
                        if (data[index] != 'O' || data[index + 1] != 'g' || data[index + 2] != 'g' || data[index + 3] != 'S' || data[index + 4] != 0)
                        {
                            continue;
                        }

                        long granule = BitConverter.ToInt64(data, index + 6);
                        if (granule <= 0 || granule > int.MaxValue)
                        {
                            return false;
                        }

                        sampleCount = (int)granule;
                        return true;
                    }
                }
            }
            catch (Exception exception)
            {
                Plugin.LogSource.LogWarning($"Could not read OGG length from '{path}': {exception.Message}");
            }

            return false;
        }

        private static byte[] ReadCommentPacket(FileStream stream, BinaryReader reader)
        {
            int packetIndex = 0;
            MemoryStream packet = new MemoryStream();

            while (stream.Position + 27 <= stream.Length)
            {
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "OggS")
                {
                    return null;
                }

                reader.ReadBytes(22);
                int segmentCount = reader.ReadByte();
                byte[] segments = reader.ReadBytes(segmentCount);
                if (segments.Length != segmentCount)
                {
                    return null;
                }

                for (int index = 0; index < segmentCount; index++)
                {
                    int length = segments[index];
                    byte[] data = reader.ReadBytes(length);
                    if (data.Length != length)
                    {
                        return null;
                    }

                    if (packetIndex == 1)
                    {
                        if (packet.Length + length > MaximumCommentPacketBytes)
                        {
                            return null;
                        }

                        packet.Write(data, 0, length);
                    }

                    if (length < 255)
                    {
                        if (packetIndex == 1)
                        {
                            return packet.ToArray();
                        }

                        packetIndex++;
                    }
                }
            }

            return null;
        }

        private static bool TryReadUInt32(byte[] data, ref int position, out uint value)
        {
            value = 0;
            if (position + 4 > data.Length)
            {
                return false;
            }

            value = BitConverter.ToUInt32(data, position);
            position += 4;
            return true;
        }

        private static bool Skip(byte[] data, ref int position, uint length)
        {
            if (length > data.Length - position)
            {
                return false;
            }

            position += (int)length;
            return true;
        }
    }
}
