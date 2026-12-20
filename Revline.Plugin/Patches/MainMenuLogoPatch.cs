using System.Collections;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Reptile;
using Revline.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Init))]
    internal static class MainMenuLogoPatch
    {
        [HarmonyPostfix]
        private static void Postfix(MainMenuManager __instance)
        {
            if (__instance.GetComponent<RevetteMenuImageController>() == null)
                __instance.gameObject.AddComponent<RevetteMenuImageController>().Initialize(__instance);
        }
    }

    internal sealed class RevetteMenuImageController : MonoBehaviour
    {
        private MainMenuManager menu;
        private Image revette;
        private TMP_Text fadeSource;
        private CanvasGroup[] fadeGroups;
        private float previousAlpha = -1f;
        private Texture2D texture;
        private Sprite sprite;

        internal void Initialize(MainMenuManager instance)
        {
            menu = instance;
            StartCoroutine(CreateWhenReady());
        }

        private IEnumerator CreateWhenReady()
        {
            Canvas canvas = null;
            for (int frame = 0; frame < 240; frame++)
            {
                if (menu == null)
                    yield break;
                if (frame % 10 == 0)
                {
                    canvas = menu.GetComponentInParent<Canvas>();
                    if (canvas == null)
                        canvas = menu.GetComponentInChildren<Canvas>(true);
                    if (canvas == null)
                    {
                        Canvas[] canvases = Resources.FindObjectsOfTypeAll<Canvas>();
                        for (int i = 0; i < canvases.Length; i++)
                        {
                            Canvas candidate = canvases[i];
                            if (candidate != null && candidate.gameObject.scene.IsValid() && candidate.isActiveAndEnabled && candidate.renderMode != RenderMode.WorldSpace)
                            {
                                if (canvas == null || candidate.GetComponent<RectTransform>().rect.width > canvas.GetComponent<RectTransform>().rect.width)
                                    canvas = candidate;
                            }
                        }
                    }
                }
                if (canvas != null && canvas.isActiveAndEnabled && canvas.transform is RectTransform)
                    break;
                yield return null;
            }
            if (canvas == null || !(canvas.transform is RectTransform canvasRect))
            {
                Debug.LogWarning("[Revline] Revette menu: active UI canvas not found.");
                yield break;
            }

            texture = RevlineCommonAssets.GetTexture("revette-menu.png");
            if (texture == null)
            {
                Debug.LogWarning("[Revline] Revette menu: revette-menu texture not found in the revline-common bundle.");
                yield break;
            }

            GameObject icon = new GameObject("Revette Menu", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(canvasRect, false);
            revette = icon.GetComponent<Image>();
            sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            revette.sprite = sprite;
            revette.raycastTarget = false;
            revette.preserveAspect = true;
            RectTransform rect = (RectTransform)icon.transform;
            rect.anchorMin = new Vector2(0.573f, 0.188f);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            float height = canvasRect.rect.height * 0.14f;
            rect.sizeDelta = new Vector2(height * texture.width / texture.height, height);
            icon.transform.SetAsLastSibling();
            Canvas overlay = icon.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 200;

            var firstField = AccessTools.Field(typeof(AMenuController), "firstMenuButton");
            if (firstField != null)
            {
                object firstButton = firstField.GetValue(menu);
                Component firstComponent = firstButton as Component;
                GameObject firstObject = firstButton as GameObject;
                if (firstComponent != null)
                    fadeSource = firstComponent.GetComponentInChildren<TMP_Text>(true);
                else if (firstObject != null)
                    fadeSource = firstObject.GetComponentInChildren<TMP_Text>(true);
            }
            if (fadeSource == null)
            {
                TMP_Text[] labels = menu.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < labels.Length; i++)
                {
                    if (labels[i].text.Trim().Equals("Start Game", System.StringComparison.OrdinalIgnoreCase))
                    {
                        fadeSource = labels[i];
                        break;
                    }
                }
            }
            if (fadeSource != null)
                fadeGroups = fadeSource.GetComponentsInParent<CanvasGroup>(true);
            else
                Debug.LogWarning("[Revline] Revette menu: Start Game text fade source not found.");
            SyncOpacity();
            // Debug.Log("[Revline] Revette menu: created from " + path + " on " + canvas.name
            // + ", canvas size " + canvasRect.rect.size + ", image position " + rect.anchoredPosition
            // + ", screen anchor " + rect.anchorMin + ", fade source " + (fadeSource != null ? fadeSource.name : "none"));
        }

        private void LateUpdate()
        {
            if (revette != null)
                SyncOpacity();
        }

        private void SyncOpacity()
        {
            if (fadeSource == null || revette == null)
                return;

            float alpha = fadeSource.gameObject.activeInHierarchy
                ? fadeSource.alpha * fadeSource.canvasRenderer.GetAlpha() : 0f;
            if (fadeGroups != null)
                for (int i = 0; i < fadeGroups.Length; i++)
                    if (fadeGroups[i] != null && fadeGroups[i].isActiveAndEnabled)
                        alpha *= fadeGroups[i].alpha;

            alpha = Mathf.Clamp01(alpha);
            if (!Mathf.Approximately(alpha, previousAlpha))
            {
                Color color = revette.color;
                color.a = alpha;
                revette.color = color;
                previousAlpha = alpha;
            }
        }

        private void OnDestroy()
        {
            if (sprite != null)
                Destroy(sprite);
        }
    }
}
