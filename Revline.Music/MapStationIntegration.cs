using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace Revline.Music
{
    internal sealed class MapStationStageInfo
    {
        internal int StageId;
        internal string DisplayName;
        internal string InternalName;
        internal string AuthorName;
        internal object RuntimeStage;
    }

    internal static class MapStationIntegration
    {
        private static readonly Dictionary<int, MapStationStageInfo> StagesById = new Dictionary<int, MapStationStageInfo>();
        private static Type apiManagerType;
        private static Type apiType;
        private static Type stageType;
        private static EventInfo initializedEvent;
        private static Delegate initializedHandler;
        private static object api;

        internal static bool IsAvailable => apiManagerType != null && apiType != null && stageType != null;

        internal static void Initialize()
        {
            apiManagerType = FindType("MapStation.API.APIManager");
            apiType = FindType("MapStation.API.IMapStationAPI");
            stageType = FindType("MapStation.API.ICustomStage");

            if (!IsAvailable)
            {
                Plugin.LogSource.LogInfo("MapStation API was not found. Revline.Music will remain inactive on normal stages.");
                return;
            }

            initializedEvent = apiManagerType.GetEvent("OnInitialized", BindingFlags.Static | BindingFlags.Public);
            if (initializedEvent != null)
            {
                MethodInfo method = typeof(MapStationIntegration).GetMethod(nameof(OnInitialized), BindingFlags.Static | BindingFlags.NonPublic);
                initializedHandler = Delegate.CreateDelegate(initializedEvent.EventHandlerType, method);
                initializedEvent.AddEventHandler(null, initializedHandler);
            }

            if (IsInitialized() || GetApi() != null)
            {
                OnInitialized();
            }
        }

        internal static void Shutdown()
        {
            if (initializedEvent != null && initializedHandler != null)
            {
                initializedEvent.RemoveEventHandler(null, initializedHandler);
            }
        }

        internal static bool TryGetStage(int stageId, out MapStationStageInfo stage)
        {
            if (StagesById.TryGetValue(stageId, out stage))
            {
                return true;
            }

            if (api == null)
            {
                api = GetApi();
            }

            if (api != null)
            {
                MethodInfo getStageMethod = apiType.GetMethod("GetCustomStageByID", BindingFlags.Instance | BindingFlags.Public);
                object customStage = getStageMethod?.Invoke(api, new object[] { stageId });
                if (customStage != null)
                {
                    stage = CreateStageInfo(customStage);
                    StagesById[stageId] = stage;
                    return true;
                }
            }

            RefreshStages();
            return StagesById.TryGetValue(stageId, out stage);
        }

        private static void OnInitialized()
        {
            api = GetApi();
            RefreshStages();
        }

        private static object GetApi()
        {
            FieldInfo field = apiManagerType?.GetField("API", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return field?.GetValue(null);
        }

        private static bool IsInitialized()
        {
            FieldInfo field = apiManagerType?.GetField("Initialized", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return field != null && field.GetValue(null) is bool initialized && initialized;
        }

        private static void RefreshStages()
        {
            if (api == null)
            {
                api = GetApi();
            }

            if (api == null)
            {
                return;
            }

            PropertyInfo customStagesProperty = apiType.GetProperty("CustomStages", BindingFlags.Instance | BindingFlags.Public);
            IEnumerable customStages = customStagesProperty?.GetValue(api) as IEnumerable;
            if (customStages == null)
            {
                return;
            }

            StagesById.Clear();
            foreach (object customStage in customStages)
            {
                if (customStage == null)
                {
                    continue;
                }

                MapStationStageInfo stage = CreateStageInfo(customStage);
                StagesById[stage.StageId] = stage;
            }
        }

        private static MapStationStageInfo CreateStageInfo(object customStage)
        {
            PropertyInfo displayNameProperty = stageType.GetProperty("DisplayName");
            PropertyInfo internalNameProperty = stageType.GetProperty("InternalName");
            PropertyInfo authorNameProperty = stageType.GetProperty("AuthorName");
            PropertyInfo stageIdProperty = stageType.GetProperty("StageID");

            return new MapStationStageInfo
            {
                StageId = Convert.ToInt32(stageIdProperty.GetValue(customStage)),
                DisplayName = displayNameProperty?.GetValue(customStage) as string,
                InternalName = internalNameProperty?.GetValue(customStage) as string,
                AuthorName = authorNameProperty?.GetValue(customStage) as string,
                RuntimeStage = customStage
            };
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }
    }
}
