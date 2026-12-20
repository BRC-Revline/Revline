using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Reptile;
using UnityEngine;

namespace Revline.Revette
{
    public static class RevetteCharacter
    {
        private static readonly Guid RevetteGuid = new Guid("3865fdf1-c4d3-4f9b-81b6-ae865ddd6e11");
        private static readonly Guid CelineGuid = new Guid("c14f3ca2-29ec-4ca8-b880-03c9412559e4");
        private static readonly Guid OldheadGuid = new Guid("c6b8397d-d1ee-4231-a3f1-dabe64f6c5d2");
        private static bool resolved;
        private static bool celineResolved;
        private static bool oldheadResolved;
        private static Characters revette = Characters.dj;
        private static Characters celine = Characters.NONE;
        private static Characters oldhead = Characters.NONE;

        public static Characters Get()
        {
            if (!resolved)
            {
                resolved = true;
                revette = Find(RevetteGuid, Characters.dj);
            }
            return revette;
        }

        public static Characters GetCeline()
        {
            if (!celineResolved)
            {
                celineResolved = true;
                celine = Find(CelineGuid, Characters.NONE);
            }
            return celine;
        }

        public static Characters GetOldhead()
        {
            if (!oldheadResolved)
            {
                oldheadResolved = true;
                oldhead = Find(OldheadGuid, Characters.NONE);
            }
            return oldhead;
        }

        private static Characters Find(Guid id, Characters fallback)
        {
            var database = GetTypeByName("CrewBoomAPI.CrewBoomAPIDatabase");
            var field = database?.GetField("_userCharacters", BindingFlags.Static | BindingFlags.NonPublic);
            var guids = field?.GetValue(null) as Dictionary<int, Guid>;
            if (guids == null)
                return fallback;
            foreach (var pair in guids)
            {
                if (pair.Value == id)
                    return (Characters)pair.Key;
            }
            return fallback;
        }

        public static void WaitForLoad(Player actor, Characters character)
        {
            if (character <= Characters.MAX)
                return;
            var type = GetTypeByName("CrewBoom.Behaviours.PlayerStreamingComponent");
            var component = type != null ? actor.GetComponent(type) : null;
            if (component == null)
                return;
            type.GetMethod("WaitForLoadSync", BindingFlags.Public | BindingFlags.Instance)?.Invoke(component, null);
        }

        public static void KeepLoaded(GameObject visual, Characters character)
        {
            if (character <= Characters.MAX)
                return;
            var database = GetTypeByName("CrewBoom.CharacterDatabase");
            var streamer = GetTypeByName("CrewBoom.Behaviours.GenericCharacterStreamer");
            var getCharacter = database?.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(method => method.Name == "GetCharacter" && method.GetParameters()[0].ParameterType == typeof(Characters));
            if (getCharacter == null || streamer == null)
                return;
            var args = new object[] { character, null };
            if (!(bool)getCharacter.Invoke(null, args) || args[1] == null)
                return;
            streamer.GetMethod("Create", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { visual, args[1] });
        }

        private static Type GetTypeByName(string name)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Reverse())
            {
                var type = assembly.GetType(name, false);
                if (type != null)
                    return type;
            }
            return null;
        }
    }
}
