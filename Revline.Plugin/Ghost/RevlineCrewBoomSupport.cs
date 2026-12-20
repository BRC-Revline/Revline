using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Revline.Plugin.Ghost
{
    internal static class RevlineCrewBoomSupport
    {
        public static Guid GetGuid(int character)
        {
            var characterDatabase = GetTypeByName("CrewBoomAPI.CrewBoomAPIDatabase");
            var guids = characterDatabase.GetField("_userCharacters", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) as Dictionary<int, Guid>;
            return guids[character];
        }

        public static int GetCharacter(Guid guid)
        {
            if (TryGetCharacter(guid, out var character))
                return character;
            throw new KeyNotFoundException();
        }

        public static bool TryGetCharacter(Guid guid, out int character)
        {
            character = -1;
            var characterDatabase = GetTypeByName("CrewBoomAPI.CrewBoomAPIDatabase");
            if (characterDatabase == null)
                return false;
            var field = characterDatabase.GetField("_userCharacters", BindingFlags.Static | BindingFlags.NonPublic);
            if (field == null)
                return false;
            var guids = field.GetValue(null) as Dictionary<int, Guid>;
            if (guids == null)
                return false;
            foreach (var pair in guids)
            {
                if (pair.Value == guid)
                {
                    character = pair.Key;
                    return true;
                }
            }
            return false;
        }

        private static Type GetTypeByName(string name)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Reverse())
            {
                var type = assembly.GetType(name);
                if (type != null)
                    return type;
            }
            return null;
        }
    }
}
