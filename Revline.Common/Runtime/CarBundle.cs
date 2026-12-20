using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Revline.Common
{
    public class CarBundle
    {
        public string Name;
        public AssetBundle Bundle;
        public string Path;

        public CarBundle(string path, bool isolateCabIdentity = false) // loads custom car prefabs
        {
            Path = System.IO.Path.GetFullPath(path);
            Name = System.IO.Path.GetFileNameWithoutExtension(Path);
            Bundle = isolateCabIdentity ? LoadIsolatedBundle(Path) : AssetBundle.LoadFromFile(Path);
            if (Bundle == null)
                throw new IOException($"Unity could not load {Path}. Make sure it is the Revline bundle with a unique internal CAB identity and that no second copy of the same bundle is already loaded.");

            if (string.Equals(System.IO.Path.GetFileName(Path), "revline", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Bundle.name, "revline", StringComparison.OrdinalIgnoreCase))
            {
                var internalName = Bundle.name;
                Bundle.Unload(true);
                Bundle = null;
                throw new InvalidDataException($"The Revline asset bundle reports the name '{internalName}' instead of 'revline'.");
            }
        }

        private static AssetBundle LoadIsolatedBundle(string path)
        {
            var data = File.ReadAllBytes(path);
            var cabIndex = FindCabIdentity(data);
            if (cabIndex < 0)
                return AssetBundle.LoadFromMemory(data);

            byte[] identityHash;
            using (var sha256 = SHA256.Create())
                identityHash = sha256.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant()));
            var replacement = Encoding.ASCII.GetBytes("CAB-" + BitConverter.ToString(identityHash, 0, 16).Replace("-", string.Empty).ToLowerInvariant());
            var original = new byte[replacement.Length];
            Buffer.BlockCopy(data, cabIndex, original, 0, original.Length);
            for (var index = 0; index <= data.Length - original.Length; index++)
            {
                var matches = true;
                for (var offset = 0; offset < original.Length; offset++)
                {
                    if (data[index + offset] == original[offset])
                        continue;
                    matches = false;
                    break;
                }
                if (matches)
                    Buffer.BlockCopy(replacement, 0, data, index, replacement.Length);
            }
            return AssetBundle.LoadFromMemory(data);
        }

        private static int FindCabIdentity(byte[] data)
        {
            for (var index = 0; index <= data.Length - 36; index++)
            {
                if (data[index] != 'C' || data[index + 1] != 'A' || data[index + 2] != 'B' || data[index + 3] != '-')
                    continue;
                var valid = true;
                for (var offset = 4; offset < 36; offset++)
                {
                    var value = data[index + offset];
                    if ((value >= '0' && value <= '9') || (value >= 'a' && value <= 'f') || (value >= 'A' && value <= 'F'))
                        continue;
                    valid = false;
                    break;
                }
                if (valid)
                    return index;
            }
            return -1;
        }
    }
}
