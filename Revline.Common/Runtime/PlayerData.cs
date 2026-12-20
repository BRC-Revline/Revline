using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common
{
    public enum RevlineControl
    {
        Accelerate,
        Brake,
        SwapUI,
        HornItem,
        HopLeft,
        HopRight,
        CameraDistance,
        ReverseCamera
    }

    public class PlayerData
    {
        public static PlayerData Instance { get; private set; } // stores selected car/recolor

        public bool MutePlayers
        {
            get
            {
                return _data.MutePlayers;
            }
            set
            {
                _data.MutePlayers = value;
            }
        }
        public EngineType EngineType
        {
            get
            {
                return _data.EngineType;
            }
            set
            {
                _data.EngineType = value;
                _data.EngineTypeInitialized = true;
            }
        }
        public FavoriteColor FavoriteColor
        {
            get
            {
                return (FavoriteColor)_data.FavoriteColor;
            }
            set
            {
                _data.FavoriteColor = (int)value;
                _data.FavoriteColorInitialized = true;
                _dirty = true;
            }
        }
        public bool FavoriteColorInitialized => _data.FavoriteColorInitialized;
        public bool AutoRecover
        {
            get
            {
                return _data.AutoRecover;
            }
            set
            {
                _data.AutoRecover = value;
            }
        }
        public CameraPreset CameraPreset
        {
            get
            {
                return _data.CameraPreset;
            }
            set
            {
                if (_data.CameraPreset == value)
                    return;
                _data.CameraPreset = value;
                _dirty = true;
            }
        }
        public SpeedometerLayout SpeedometerLayout
        {
            get
            {
                return _data.SpeedometerLayout;
            }
            set
            {
                if (_data.SpeedometerLayout == value)
                    return;
                _data.SpeedometerLayout = value;
                _dirty = true;
            }
        }
        public int QuickRaces => _data.QuickRaces;
        public int OnlineRaces => _data.OnlineRaces;
        public int RacesWon => _data.RacesWon;
        public int TotalRaces => _data.TotalRaces;
        public int TimeTrials => _data.TimeTrials;
        public int Boosts => _data.Boosts;
        public int Crashes => _data.Crashes;
        public int Falls => _data.Falls;

        public void RecordQuickRace() { Increment(ref _data.QuickRaces); Increment(ref _data.TotalRaces); RevlineChallenges.CheckStats(); }
        public void RecordOnlineRace() { Increment(ref _data.OnlineRaces); Increment(ref _data.TotalRaces); RevlineChallenges.CheckStats(); }
        public void RecordTimeTrial() { Increment(ref _data.TimeTrials); RevlineChallenges.CheckStats(); }
        public void RecordRaceWon() { Increment(ref _data.RacesWon); RevlineChallenges.CheckStats(); }
        public void RecordBoost() { Increment(ref _data.Boosts, 999999); RevlineChallenges.CheckStats(); }
        public void RecordCrash() { Increment(ref _data.Crashes); }
        public void RecordFall() { Increment(ref _data.Falls); }
        public string SelectedKart
        {
            get { return _data.SelectedKart; }
            set
            {
                if (_data.SelectedKart == value)
                    return;
                _data.SelectedKart = value;
                _dirty = true;
            }
        }
        public int Rep => _data.Rep;
        public bool IsChallengeCompleted(string id) => _data.CompletedChallenges.Contains(id);
        public int VisitedTrackCount => _data.VisitedTracks.Count;

        public void VisitTrack(string track)
        {
            if (_data.VisitedTracks.Contains(track))
                return;
            _data.VisitedTracks.Add(track);
            _dirty = true;
        }

        public void CompleteChallenge(string id, int rep)
        {
            if (_data.CompletedChallenges.Contains(id))
                return;
            _data.CompletedChallenges.Add(id);
            _data.Rep = Math.Min(999999, _data.Rep + Math.Max(0, rep));
            _dirty = true;
        }
        public bool RevetteTutorialComplete
        {
            get
            {
                return _data.RevetteTutorialComplete;
            }
            set
            {
                if (_data.RevetteTutorialComplete == value)
                    return;
                _data.RevetteTutorialComplete = value;
                _dirty = true;
            }
        }
        public int RevetteState
        {
            get { return _data.RevetteState; }
            set
            {
                if (_data.RevetteState == value)
                    return;
                _data.RevetteState = value;
                _dirty = true;
            }
        }
        public bool RevettePitStopUnlocked
        {
            get { return _data.RevettePitStopUnlocked; }
            set
            {
                if (_data.RevettePitStopUnlocked == value)
                    return;
                _data.RevettePitStopUnlocked = value;
                _dirty = true;
            }
        }
        public bool VellaCityExitHintShown
        {
            get { return _data.VellaCityExitHintShown; }
            set
            {
                if (_data.VellaCityExitHintShown == value)
                    return;
                _data.VellaCityExitHintShown = value;
                _dirty = true;
            }
        }
        public bool RevetteUnlocked
        {
            get { return _data.RevetteUnlocked; }
            set
            {
                if (_data.RevetteUnlocked == value)
                    return;
                _data.RevetteUnlocked = value;
                _dirty = true;
            }
        }
        public bool EvilRevetteUnlocked
        {
            get { return _data.EvilRevetteUnlocked; }
            set
            {
                if (_data.EvilRevetteUnlocked == value)
                    return;
                _data.EvilRevetteUnlocked = value;
                _dirty = true;
            }
        }
        public bool HasStoryFlag(string id) => _data.StoryFlags.Contains(id);

        public void SetStoryFlag(string id)
        {
            if (_data.StoryFlags.Contains(id))
                return;
            _data.StoryFlags.Add(id);
            _dirty = true;
        }

        public int VellaGraffitiRep => _data.VellaGraffitiRep;
        public int VellaGraffitiTotal => _data.VellaGraffitiTotal;

        public bool SetVellaGraffiti(int rep, int total)
        {
            if (_data.VellaGraffitiRep == rep && _data.VellaGraffitiTotal == total)
                return false;
            _data.VellaGraffitiRep = rep;
            _data.VellaGraffitiTotal = total;
            _dirty = true;
            return true;
        }

        public int CelineQuestStep
        {
            get { return _data.CelineQuestStep; }
            set
            {
                if (_data.CelineQuestStep == value)
                    return;
                _data.CelineQuestStep = value;
                _dirty = true;
            }
        }
        public int RevetteRaces => _data.RevetteRaces;
        public void RecordRevetteRace() { Increment(ref _data.RevetteRaces); }
        public void ResetRevetteRaces()
        {
            if (_data.RevetteRaces == 0)
                return;
            _data.RevetteRaces = 0;
            _dirty = true;
        }

        public List<string> RevetteMessages => _data.RevetteMessages;
        public bool HasRevetteMessage(string id) => _data.RevetteMessages.Contains(id);
        public bool HasSeenRevetteMessage(string id) => _data.RevetteSeenMessages.Contains(id);

        public void AddRevetteMessage(string id)
        {
            if (_data.RevetteMessages.Contains(id))
                return;
            _data.RevetteMessages.Add(id);
            _dirty = true;
        }

        public void SetRevetteMessageSeen(string id, bool seen)
        {
            if (_data.RevetteSeenMessages.Contains(id) == seen)
                return;
            if (seen)
                _data.RevetteSeenMessages.Add(id);
            else
                _data.RevetteSeenMessages.Remove(id);
            _dirty = true;
        }

        public bool IsMusicUnlocked(string id) => _data.UnlockedMusic.Contains(id);
        public bool HasSeenMusic(string id) => _data.SeenMusic.Contains(id);

        public void UnlockMusic(string id)
        {
            if (_data.UnlockedMusic.Contains(id))
                return;
            _data.UnlockedMusic.Add(id);
            _dirty = true;
        }

        public void SetMusicSeen(string id, bool seen)
        {
            if (_data.SeenMusic.Contains(id) == seen)
                return;
            if (seen)
                _data.SeenMusic.Add(id);
            else
                _data.SeenMusic.Remove(id);
            _dirty = true;
        }

        public bool IsGraffitiUnlocked(string id) => _data.UnlockedGraffiti.Contains(id);
        public bool HasSeenGraffiti(string id) => _data.SeenGraffiti.Contains(id);

        public void UnlockGraffiti(string id)
        {
            if (_data.UnlockedGraffiti.Contains(id))
                return;
            _data.UnlockedGraffiti.Add(id);
            _dirty = true;
        }

        public bool IsKartUnlocked(string id) => _data.UnlockedKarts.Contains(id);

        public void UnlockKart(string id)
        {
            if (string.IsNullOrEmpty(id) || _data.UnlockedKarts.Contains(id))
                return;
            _data.UnlockedKarts.Add(id);
            _dirty = true;
        }

        public void SetGraffitiSeen(string id, bool seen)
        {
            if (_data.SeenGraffiti.Contains(id) == seen)
                return;
            if (seen)
                _data.SeenGraffiti.Add(id);
            else
                _data.SeenGraffiti.Remove(id);
            _dirty = true;
        }

#if PLUGIN
        public static readonly int[] DefaultControlInputs =
        {
            Reptile.TRInputId.jump,
            Reptile.TRInputId.trick1,
            Reptile.TRInputId.trick2,
            Reptile.TRInputId.trick3,
            Reptile.TRInputId.switchStyle,
            Reptile.TRInputId.spray,
            Reptile.TRInputId.boost,
            Reptile.TRInputId.slide
        };

        public static int GetControlInput(RevlineControl control)
        {
            var instance = Instance;
            var inputs = instance != null && instance._data != null ? instance._data.ControlInputs : null;
            return inputs != null && inputs.Count == DefaultControlInputs.Length ? inputs[(int)control] : DefaultControlInputs[(int)control];
        }

        public void SetControlInput(RevlineControl control, int inputId)
        {
            if (_data.ControlInputs[(int)control] == inputId)
                return;
            _data.ControlInputs[(int)control] = inputId;
            _dirty = true;
        }

        public void RestoreDefaultControls()
        {
            _data.ControlInputs = new List<int>(DefaultControlInputs);
            _dirty = true;
        }

        private static bool HasValidControlInputs(List<int> inputs)
        {
            if (inputs == null || inputs.Count != DefaultControlInputs.Length)
                return false;
            foreach (var input in inputs)
            {
                if (Array.IndexOf(DefaultControlInputs, input) < 0)
                    return false;
            }
            return true;
        }
#endif

        private void Increment(ref int count, int maximum = 99999)
        {
            if (count >= maximum)
                return;
            count = Math.Min(maximum, count + 1);
            _dirty = true;
        }

        private SerializedData _data;
        private bool _dirty;

        public PlayerData()
        {
            Instance = this;
        }
#if PLUGIN
        public void LoadOrCreate()
        {
            try
            {
                var saveLocation = GetSaveLocation();
                var legacySaveLocation = saveLocation + ".json";
                if (!File.Exists(saveLocation) && File.Exists(legacySaveLocation))
                    File.Move(legacySaveLocation, saveLocation);
                _data = JsonUtility.FromJson<SerializedData>(File.ReadAllText(saveLocation));
            }
            catch(Exception /* e */)
            {
                _data = new SerializedData();
            }

            if (_data.RevetteMessages == null)
                _data.RevetteMessages = new List<string>();
            if (_data.RevetteSeenMessages == null)
                _data.RevetteSeenMessages = new List<string>();
            if (_data.UnlockedMusic == null)
                _data.UnlockedMusic = new List<string>();
            if (_data.SeenMusic == null)
                _data.SeenMusic = new List<string>();
            if (_data.UnlockedGraffiti == null)
                _data.UnlockedGraffiti = new List<string>();
            if (_data.SeenGraffiti == null)
                _data.SeenGraffiti = new List<string>();
            if (_data.CompletedChallenges == null)
                _data.CompletedChallenges = new List<string>();
            if (_data.UnlockedKarts == null)
                _data.UnlockedKarts = new List<string>();
            if (_data.StoryFlags == null)
                _data.StoryFlags = new List<string>();
            if (_data.VisitedTracks == null)
                _data.VisitedTracks = new List<string>();
            if (!HasValidControlInputs(_data.ControlInputs))
                _data.ControlInputs = new List<int>(DefaultControlInputs);

            if (!_data.EngineTypeInitialized)
            {
                _data.EngineType = EngineTypeTuning.ToEngineType(CarController.Config.DefaultEngine);
                _data.EngineTypeInitialized = true;
                Save();
            }

            if (!_data.FavoriteColorInitialized)
            {
                _data.FavoriteColor = (int)CarController.Config.PlayerIconColor;
                _data.FavoriteColorInitialized = true;
                Save();
            }

            if (!Enum.IsDefined(typeof(Revline.Common.CameraPreset), _data.CameraPreset))
                _data.CameraPreset = Revline.Common.CameraPreset.Near;
            if (!Enum.IsDefined(typeof(Revline.Common.SpeedometerLayout), _data.SpeedometerLayout))
                _data.SpeedometerLayout = Revline.Common.SpeedometerLayout.Default;
            CarSpeedometerHud.SetLayout(_data.SpeedometerLayout);
            CarController.OnPlayerExitingCar += SaveIfDirty;
            Application.quitting += SaveIfDirty;
        }

        public void SaveIfDirty()
        {
            if (_dirty)
                Save();
        }

        public void Save()
        {
            _dirty = false;
            var jsonData = JsonUtility.ToJson(_data, true);
            var saveDirectory = Path.GetDirectoryName(GetSaveLocation());
            Directory.CreateDirectory(saveDirectory);
            File.WriteAllText(GetSaveLocation(), jsonData);
        }

        private string GetSaveLocation()
        {
            return Path.Combine(BepInEx.Paths.ConfigPath, "Revline", "playerdata");
        }
#endif

        [Serializable]
        public class SerializedData
        {
            public int QuickRaces;
            public int OnlineRaces;
            public int RacesWon;
            public int TotalRaces;
            public int TimeTrials;
            public int Boosts;
            public int Crashes;
            public int Falls;
            public bool MutePlayers = false;
            public bool AutoRecover = true;
            public EngineType EngineType = Revline.Common.EngineType.Balanced;
            public bool EngineTypeInitialized = false;
            public int FavoriteColor;
            public bool FavoriteColorInitialized = false;
            public CameraPreset CameraPreset = Revline.Common.CameraPreset.Near;
            public SpeedometerLayout SpeedometerLayout = Revline.Common.SpeedometerLayout.Default;
            public bool RevetteTutorialComplete = false;
            public int RevetteState = 0;
            public bool RevettePitStopUnlocked = false;
            public bool VellaCityExitHintShown = false;
            public bool RevetteUnlocked = false;
            public bool EvilRevetteUnlocked = false;
            public int RevetteRaces;
            public List<string> StoryFlags = new List<string>();
            public int CelineQuestStep;
            public int VellaGraffitiRep;
            public int VellaGraffitiTotal;
            public List<string> RevetteMessages = new List<string>();
            public List<string> RevetteSeenMessages = new List<string>();
            public List<string> UnlockedMusic = new List<string>();
            public List<string> SeenMusic = new List<string>();
            public List<string> UnlockedGraffiti = new List<string>();
            public List<string> SeenGraffiti = new List<string>();
            public List<int> ControlInputs = new List<int>();
            public int Rep;
            public List<string> CompletedChallenges = new List<string>();
            public List<string> VisitedTracks = new List<string>();
            public string SelectedKart = "";
            public List<string> UnlockedKarts = new List<string>();
        }
    }
}
