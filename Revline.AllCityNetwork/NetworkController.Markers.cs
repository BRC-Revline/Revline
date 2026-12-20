using BombRushMP.Plugin;
using Revline.Common;
using Reptile;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public partial class NetworkController : MonoBehaviour
    {
        private void ApplyNameplateVisibility()
        {
            var client = ClientController.Instance;
            if (client == null || client.Players == null)
                return;
            var online = OnlineRaceManager.Instance;
            var inLobby = online != null && online.InLobby;
            var controller = CarController.Instance;
            var hideAll = CarController.Config != null && CarController.Config.HidePlayerNames && controller != null && controller.CurrentCar != null;
            var markerCount = GetPlacementMarkerCount();
            var showMarkers = inLobby && markerCount > 0 && online.TryGetRaceLeaders(markerCount, _raceLeaders);
            ResolveRaceLeaders(showMarkers);
            for (var index = 0; index < PlacementMarkerCount; index++)
                _placementMarkerNameplates[index] = null;
            foreach (var pair in client.Players)
            {
                if (pair.Key == client.LocalID)
                    continue;
                var namePlate = pair.Value != null ? pair.Value.NamePlate : null;
                var label = namePlate != null ? namePlate.Label : null;
                if (label == null)
                    continue;
                var hide = hideAll || (inLobby && !online.IsMember(pair.Key));
                if (label.enabled == hide)
                    label.enabled = !hide;
                var place = showMarkers && !hide ? _appliedRaceLeaders.IndexOf(pair.Key) : -1;
                if (place >= 0)
                    _placementMarkerNameplates[place] = namePlate.transform;
            }
            for (var index = 0; index < PlacementMarkerCount; index++)
                UpdatePlacementMarker(index, _placementMarkerNameplates[index], index < _appliedRaceLeaders.Count ? _appliedRaceLeaders[index] : (ushort)0);
        }

        private void ResolveRaceLeaders(bool showMarkers)
        {
            if (!showMarkers || _appliedRaceLeaders.Count != _raceLeaders.Count)
            {
                CommitRaceLeaders();
                return;
            }
            if (HasSameRaceLeaders(_raceLeaders, _appliedRaceLeaders))
            {
                _raceLeadersPendingSince = -1f;
                return;
            }
            var now = Time.unscaledTime;
            if (_raceLeadersPendingSince < 0f || !HasSameRaceLeaders(_raceLeaders, _pendingRaceLeaders))
            {
                _pendingRaceLeaders.Clear();
                _pendingRaceLeaders.AddRange(_raceLeaders);
                _raceLeadersPendingSince = now;
            }
            if (now - _raceLeadersPendingSince >= OnlineRaceManager.RacePositionChangeDelay)
                CommitRaceLeaders();
        }

        private void CommitRaceLeaders()
        {
            _appliedRaceLeaders.Clear();
            _appliedRaceLeaders.AddRange(_raceLeaders);
            _raceLeadersPendingSince = -1f;
        }

        private static bool HasSameRaceLeaders(List<ushort> a, List<ushort> b)
        {
            if (a.Count != b.Count)
                return false;
            for (var i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        private static int GetPlacementMarkerCount()
        {
            if (CarController.Config == null)
                return 0;
            switch (CarController.Config.PlacementMarkers)
            {
                case PlacementMarkerMode.Top4: return 4;
                case PlacementMarkerMode.Top3: return 3;
                case PlacementMarkerMode.FirstOnly: return 1;
                default: return 0;
            }
        }

        private void UpdatePlacementMarker(int place, Transform nameplate, ushort playerId)
        {
            var placementMarker = _placementMarkers[place];
            if (nameplate == null)
            {
                if (placementMarker != null && placementMarker.Root != null && placementMarker.Root.activeSelf)
                    placementMarker.Root.SetActive(false);
                return;
            }
            if (placementMarker == null || placementMarker.Root == null)
            {
                placementMarker = CreatePlacementMarker(place);
                _placementMarkers[place] = placementMarker;
            }
            var marker = placementMarker.Root.transform;
            if (marker.parent != nameplate)
            {
                marker.SetParent(nameplate, false);
                marker.localPosition = Vector3.up * PlacementMarkerHeight;
                marker.localRotation = Quaternion.identity;
            }
            if (!placementMarker.Root.activeSelf)
                placementMarker.Root.SetActive(true);
            var color = GetPlayerIconColor(playerId);
            if (color != placementMarker.Color)
            {
                placementMarker.Color = color;
                var triangleColor = MinimapHud.GetMarkerColor(color);
                for (var index = 6; index < placementMarker.TriangleColors.Length; index++)
                    placementMarker.TriangleColors[index] = triangleColor;
                placementMarker.Triangle.colors32 = placementMarker.TriangleColors;
            }
            var gameplayCamera = GameplayCamera.instance;
            var camera = gameplayCamera != null ? gameplayCamera.GetComponent<Camera>() : Camera.main;
            if (camera != null)
                marker.localScale = Vector3.one * Mathf.Clamp(Vector3.Distance(camera.transform.position, marker.position) / PlacementMarkerReferenceDistance, PlacementMarkerMinScale, PlacementMarkerMaxScale);
        }

        private static PlacementMarker CreatePlacementMarker(int place)
        {
            var root = new GameObject("Revline Placement Marker " + (place + 1));
            var font = OnlineRaceManager.RankFont != null ? OnlineRaceManager.RankFont() : null;
            var textObject = new GameObject("Placement Marker Text");
            textObject.transform.SetParent(root.transform, false);
            var text = textObject.AddComponent<TextMeshPro>();
            text.rectTransform.sizeDelta = Vector2.zero;
            text.rectTransform.localPosition = Vector3.up * (PlacementMarkerTriangleHeight + PlacementMarkerTextGap);
            if (font != null)
                text.font = font;
            text.fontSize = PlacementMarkerFontSize;
            text.alignment = TextAlignmentOptions.Baseline;
            text.enableWordWrapping = false;
            text.sortingOrder = 2;
            text.enableVertexGradient = true;
            text.colorGradient = new VertexGradient(PlacementMarkerTopColors[place], PlacementMarkerTopColors[place], PlacementMarkerBottomColors[place], PlacementMarkerBottomColors[place]);
            text.fontSharedMaterial = RevlineTextOutline.GetMaterial(text.font, text.fontSize, PlacementMarkerOutline, PlacementMarkerShadow);
            RevlineTextOutline.RegisterMaterial(PlacementMarkerSuffixMaterialName, text, 0.7f, PlacementMarkerOutline * 1.3f, PlacementMarkerShadow * 1.3f);
            text.text = PlacementMarkerTexts[place];
            var triangle = CreatePlacementMarkerTriangle(root.transform);
            return new PlacementMarker
            {
                Root = root,
                Triangle = triangle,
                TriangleColors = triangle.colors32
            };
        }

        private static Mesh CreatePlacementMarkerTriangle(Transform parent)
        {
            var triangleObject = new GameObject("Placement Marker Triangle", typeof(MeshFilter), typeof(MeshRenderer));
            triangleObject.transform.SetParent(parent, false);
            var halfWidth = PlacementMarkerTriangleWidth * 0.5f;
            var left = new Vector3(-halfWidth, PlacementMarkerTriangleHeight, 0f);
            var right = new Vector3(halfWidth, PlacementMarkerTriangleHeight, 0f);
            var tip = Vector3.zero;
            var sideA = Vector3.Distance(right, tip);
            var sideB = Vector3.Distance(tip, left);
            var sideC = Vector3.Distance(left, right);
            var perimeter = sideA + sideB + sideC;
            var center = (left * sideA + right * sideB + tip * sideC) / perimeter;
            var inradius = PlacementMarkerTriangleWidth * PlacementMarkerTriangleHeight / perimeter;
            var outlineScale = (inradius + PlacementMarkerOutline * 1.3f * 0.1f) / inradius;
            var shadow = (Vector3)(PlacementMarkerShadow * 1.3f * 0.1f);
            var mesh = new Mesh { name = "Placement Marker Triangle" };
            mesh.vertices = new[]
            {
                center + (left - center) * outlineScale + shadow,
                center + (right - center) * outlineScale + shadow,
                center + (tip - center) * outlineScale + shadow,
                center + (left - center) * outlineScale,
                center + (right - center) * outlineScale,
                center + (tip - center) * outlineScale,
                left,
                right,
                tip
            };
            var black = new Color32(0, 0, 0, 255);
            mesh.colors32 = new[] { black, black, black, black, black, black, black, black, black };
            mesh.triangles = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
            mesh.RecalculateBounds();
            triangleObject.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = triangleObject.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
            renderer.sortingOrder = 2;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return mesh;
        }
    }
}
