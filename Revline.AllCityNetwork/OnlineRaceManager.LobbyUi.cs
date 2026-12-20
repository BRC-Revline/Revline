using BombRushMP.Plugin;
using System;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed partial class OnlineRaceManager : MonoBehaviour
    {
        // Native lobby UI
        private void ApplyLobbyUi()
        {
            var lobbyUi = LobbyUI.Instance;
            if (lobbyUi == null)
                return;

            if (_cachedLobbyUi != lobbyUi)
            {
                RestoreLobbyUi();
                _cachedLobbyUi = lobbyUi;
                var root = lobbyUi.transform;
                var canvasTransform = FindDeepChild(root, "Canvas");
                _cachedLobbyCanvas = canvasTransform != null ? canvasTransform.GetComponent<Canvas>() : null;
                _cachedLobbyCanvasGroup = canvasTransform != null ? canvasTransform.GetComponent<CanvasGroup>() : null;
                if (canvasTransform != null && _cachedLobbyCanvasGroup == null)
                    _cachedLobbyCanvasGroup = canvasTransform.gameObject.AddComponent<CanvasGroup>();
                var lobbySettings = FindDeepChild(root, "Lobby Settings");
                var gameplayUi = FindDeepChild(root, "Gameplay UI");
                var lobbyName = FindDeepChild(root, "Lobby Name");
                _cachedLobbySettings = lobbySettings != null ? lobbySettings.gameObject : null;
                _cachedGameplayUi = gameplayUi != null ? gameplayUi.gameObject : null;
                _cachedLobbyName = lobbyName != null ? FindTextComponent(lobbyName) : null;
                _cachedLobbyNameTextProperty = _cachedLobbyName != null ? _cachedLobbyName.GetType().GetProperty("text") : null;
                _originalLobbySettingsActive = _cachedLobbySettings != null && _cachedLobbySettings.activeSelf;
                _originalGameplayUiActive = _cachedGameplayUi != null && _cachedGameplayUi.activeSelf;
                _originalLobbyName = GetText(_cachedLobbyName, _cachedLobbyNameTextProperty);
                _originalLobbyCanvasEnabled = _cachedLobbyCanvas != null && _cachedLobbyCanvas.enabled;
                _originalLobbyCanvasAlpha = _cachedLobbyCanvasGroup != null ? _cachedLobbyCanvasGroup.alpha : 1f;
                _originalLobbyCanvasInteractable = _cachedLobbyCanvasGroup == null || _cachedLobbyCanvasGroup.interactable;
                _originalLobbyCanvasBlocksRaycasts = _cachedLobbyCanvasGroup == null || _cachedLobbyCanvasGroup.blocksRaycasts;
            }

            if (_cachedLobbySettings != null && _cachedLobbySettings.activeSelf)
                _cachedLobbySettings.SetActive(false);
            if (_cachedGameplayUi != null && _cachedGameplayUi.activeSelf)
                _cachedGameplayUi.SetActive(false);
            if (!string.Equals(GetText(_cachedLobbyName, _cachedLobbyNameTextProperty), "Revline Race", StringComparison.Ordinal))
                SetText(_cachedLobbyName, _cachedLobbyNameTextProperty, "Revline Race");

            SetNativeLobbyUiHidden(_hideNativeLobbyUi);
        }

        private void SetNativeLobbyUiHidden(bool hidden)
        {
            if (_cachedLobbyCanvas != null)
                _cachedLobbyCanvas.enabled = !hidden;
            if (_cachedLobbyCanvasGroup != null)
            {
                _cachedLobbyCanvasGroup.alpha = hidden ? 0f : 1f;
                _cachedLobbyCanvasGroup.interactable = !hidden;
                _cachedLobbyCanvasGroup.blocksRaycasts = !hidden;
            }
        }

        private void RestoreLobbyUi()
        {
            if (_cachedLobbySettings != null)
                _cachedLobbySettings.SetActive(_originalLobbySettingsActive);
            if (_cachedGameplayUi != null)
                _cachedGameplayUi.SetActive(_originalGameplayUiActive);
            if (_cachedLobbyName != null && _originalLobbyName != null)
                SetText(_cachedLobbyName, _cachedLobbyNameTextProperty, _originalLobbyName);
            if (_cachedLobbyCanvas != null)
                _cachedLobbyCanvas.enabled = _originalLobbyCanvasEnabled;
            if (_cachedLobbyCanvasGroup != null)
            {
                _cachedLobbyCanvasGroup.alpha = _originalLobbyCanvasAlpha;
                _cachedLobbyCanvasGroup.interactable = _originalLobbyCanvasInteractable;
                _cachedLobbyCanvasGroup.blocksRaycasts = _originalLobbyCanvasBlocksRaycasts;
            }

            _cachedLobbyUi = null;
            _cachedLobbyCanvas = null;
            _cachedLobbyCanvasGroup = null;
            _cachedLobbySettings = null;
            _cachedGameplayUi = null;
            _cachedLobbyName = null;
            _cachedLobbyNameTextProperty = null;
            _originalLobbyName = null;
            _originalLobbySettingsActive = false;
            _originalGameplayUiActive = false;
            _originalLobbyCanvasEnabled = false;
            _originalLobbyCanvasAlpha = 1f;
            _originalLobbyCanvasInteractable = true;
            _originalLobbyCanvasBlocksRaycasts = true;
        }

        private static Transform FindDeepChild(Transform root, string name)
        {
            if (root == null)
                return null;
            if (string.Equals(root.name, name, StringComparison.Ordinal))
                return root;
            for (var i = 0; i < root.childCount; i++)
            {
                var found = FindDeepChild(root.GetChild(i), name);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static Component FindTextComponent(Transform target)
        {
            if (target == null)
                return null;
            var components = target.GetComponents<Component>();
            for (var i = 0; i < components.Length; i++)
            {
                var component = components[i];
                if (component == null)
                    continue;
                var property = component.GetType().GetProperty("text");
                if (property != null && property.PropertyType == typeof(string) && property.CanRead && property.CanWrite)
                    return component;
            }
            return null;
        }

        private static string GetText(Component component, System.Reflection.PropertyInfo property)
        {
            return component != null && property != null ? property.GetValue(component, null) as string : null;
        }

        private static void SetText(Component component, System.Reflection.PropertyInfo property, string value)
        {
            if (component != null && property != null && property.CanWrite)
                property.SetValue(component, value, null);
        }
    }
}
