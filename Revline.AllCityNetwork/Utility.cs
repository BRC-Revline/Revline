using BombRushMP.Common;
using BombRushMP.Common.Packets;
using BombRushMP.Plugin;
using Reptile;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Revline.AllCityNetwork
{
    public static class Utility
    {
        // network helpers
        private static readonly Regex SanitizeSpriteRx = new Regex(@"<sprite[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SanitizeTagRx = new Regex(@"<[^>]+>", RegexOptions.Compiled);

        private static bool _displayNameResolved;
        private static Func<ClientState, bool, string> _displayNameFromStateForChat;
        private static Func<ClientState, string> _displayNameFromState;
        private static Func<string, string> _displayNameFromName;

        public static string GetClientDisplayName(ClientState state)
        {
            if (state == null)
                return null;
            ResolveDisplayNameMethods();
            try
            {
                if (_displayNameFromStateForChat != null)
                    return _displayNameFromStateForChat(state, false);
                if (_displayNameFromState != null)
                    return _displayNameFromState(state);
                if (_displayNameFromName != null)
                    return _displayNameFromName(state.Name);
            }
            catch
            {
            }
            return state.Name;
        }

        private static void ResolveDisplayNameMethods()
        {
            if (_displayNameResolved)
                return;
            _displayNameResolved = true;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var fromStateForChat = typeof(MPUtility).GetMethod("GetPlayerDisplayName", flags, null, new[] { typeof(ClientState), typeof(bool) }, null);
            if (fromStateForChat != null && fromStateForChat.ReturnType == typeof(string))
                _displayNameFromStateForChat = (Func<ClientState, bool, string>)Delegate.CreateDelegate(typeof(Func<ClientState, bool, string>), fromStateForChat);
            var fromState = typeof(MPUtility).GetMethod("GetPlayerDisplayName", flags, null, new[] { typeof(ClientState) }, null);
            if (fromState != null && fromState.ReturnType == typeof(string))
                _displayNameFromState = (Func<ClientState, string>)Delegate.CreateDelegate(typeof(Func<ClientState, string>), fromState);
            var fromName = typeof(MPUtility).GetMethod("GetPlayerDisplayName", flags, null, new[] { typeof(string) }, null);
            if (fromName != null && fromName.ReturnType == typeof(string))
                _displayNameFromName = (Func<string, string>)Delegate.CreateDelegate(typeof(Func<string, string>), fromName);
        }

        public static Player GetPlayer(ushort playerId)
        {
            if (ClientController.Instance.Players.TryGetValue(playerId, out var player))
                return player.Player;
            return null;
        }

        public static Characters GetPlayerFallbackCharacter(ushort playerId)
        {
            try
            {
                if (ClientController.Instance == null || ClientController.Instance.Players == null)
                    return Characters.metalHead;
                if (!ClientController.Instance.Players.TryGetValue(playerId, out var player) || player.ClientState == null)
                    return Characters.metalHead;
                var fallback = (Characters)player.ClientState.FallbackCharacter;
                return fallback >= Characters.MAX || fallback <= Characters.NONE ? Characters.metalHead : fallback;
            }
            catch
            {
                return Characters.metalHead;
            }
        }

        public static string GetLocalPlayerDisplayName()
        {
            try
            {
                if (ClientController.Instance == null || ClientController.Instance.Players == null)
                    return null;
                if (!ClientController.Instance.Players.TryGetValue(ClientController.Instance.LocalID, out var player))
                    return null;
                return SanitizeDisplayName(GetClientDisplayName(player.ClientState));
            }
            catch
            {
                return null;
            }
        }

        public static string GetPlayerDisplayName(ushort playerId)
        {
            try
            {
                if (ClientController.Instance == null || ClientController.Instance.Players == null)
                    return null;
                if (!ClientController.Instance.Players.TryGetValue(playerId, out var player))
                    return null;
                return SanitizeDisplayName(GetClientDisplayName(player.ClientState));
            }
            catch
            {
                return null;
            }
        }

        public static string GetPlayerDisplayNameRich(ushort playerId)
        {
            try
            {
                if (ClientController.Instance == null || ClientController.Instance.Players == null)
                    return null;
                if (!ClientController.Instance.Players.TryGetValue(playerId, out var player))
                    return null;
                return GetClientDisplayName(player.ClientState);
            }
            catch
            {
                return null;
            }
        }

        public static TMPro.TMP_SpriteAsset GetBadgeSpriteAsset()
        {
            try
            {
                return MPAssets.Instance != null ? MPAssets.Instance.Sprites : null;
            }
            catch
            {
                return null;
            }
        }

        public static string SanitizeDisplayName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                return null;
            var cleaned = SanitizeSpriteRx.Replace(rawName, string.Empty);
            cleaned = SanitizeTagRx.Replace(cleaned, string.Empty);
            cleaned = cleaned.Replace("\n", " ").Replace("\r", " ").Trim();
            return string.IsNullOrEmpty(cleaned) ? null : cleaned;
        }
    }
}
