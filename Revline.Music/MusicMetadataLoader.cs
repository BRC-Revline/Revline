using System;
using System.IO;
using UnityEngine;

namespace Revline.Music
{
    internal static class MusicMetadataLoader
    {
        internal static bool TryLoad(string metadataPath, out MusicMetadata metadata, out string error)
        {
            metadata = null;
            error = null;

            try
            {
                string json = File.ReadAllText(metadataPath);
                metadata = JsonUtility.FromJson<MusicMetadata>(json);
                if (metadata != null)
                {
                    metadata.loop = ReadLoop(json, "loop");
                    metadata.loopFinalLap = ReadLoop(json, "loopFinalLap");
                }
            }
            catch (Exception exception)
            {
                error = $"Couldn't read the music metadata '{metadataPath}': {exception.Message}";
                return false;
            }

            if (metadata == null)
            {
                error = $"Music metadata '{metadataPath}' is invalid.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(metadata.audioFile))
            {
                error = $"Music metadata '{metadataPath}' does not specify audioFile.";
                return false;
            }

            metadata.audioFileVolume = Mathf.Clamp01(metadata.audioFileVolume);
            metadata.audioFileFinalLapVolume = Mathf.Clamp01(metadata.audioFileFinalLapVolume);
            metadata.audioFileIntroVolume = Mathf.Clamp01(metadata.audioFileIntroVolume);

            if (metadata.loop == null)
            {
                metadata.loop = new LoopMetadata();
            }

            if (metadata.loopFinalLap == null)
            {
                metadata.loopFinalLap = new LoopMetadata();
            }

            return true;
        }

        private static LoopMetadata ReadLoop(string json, string key)
        {
            int keyIndex = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (keyIndex < 0)
            {
                return new LoopMetadata();
            }

            int start = keyIndex + key.Length + 2;
            while (start < json.Length && (char.IsWhiteSpace(json[start]) || json[start] == ':'))
            {
                start++;
            }

            if (start >= json.Length || json[start] != '{')
            {
                return new LoopMetadata();
            }

            int depth = 0;
            for (int i = start; i < json.Length; i++)
            {
                if (json[i] == '{')
                {
                    depth++;
                }
                else if (json[i] == '}' && --depth == 0)
                {
                    return JsonUtility.FromJson<LoopMetadata>(json.Substring(start, i - start + 1)) ?? new LoopMetadata();
                }
            }

            return new LoopMetadata();
        }
    }
}
