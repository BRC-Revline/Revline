using BombRushMP.Common;
using BombRushMP.Plugin;
using Reptile;
using System;
using System.Collections.Generic;
using System.Linq;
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
                return SanitizeDisplayName(MPUtility.GetPlayerDisplayName(player.ClientState));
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
                return SanitizeDisplayName(MPUtility.GetPlayerDisplayName(player.ClientState));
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
                return MPUtility.GetPlayerDisplayName(player.ClientState);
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
