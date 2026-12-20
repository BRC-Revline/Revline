using Revline.Common;
using Revline.Plugin.Ghost;
using Reptile;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {
        private bool FinishGhostRecording(out bool replacedExisting)
        {
            replacedExisting = false;
            var recordedGhost = _ghostRecorder.Finish(_raceTimer, _lapTimes);
            if (_onlineRaceSessionActive)
            {
                if (recordedGhost != null)
                {
                    var tempStage = Core.Instance.BaseModule.CurrentStage;
                    System.Threading.Tasks.Task.Run(() => RevlineGhostManager.SaveTempGhostFile(tempStage, recordedGhost)); // Save the Ghost
                }
                return false;
            }
            if (_ghostSaveBlocked || recordedGhost == null || _raceTimer >= MaximumTime)
                return false;
            var stage = Core.Instance.BaseModule.CurrentStage;
            var isBetter = !_personalBestAtStartValid || recordedGhost.FinishTime < _personalBestTimeAtStart;
            if (!isBetter)
            {
                if (Plugin.TimeTrialGhostSavingAlways)
                    StartCoroutine(SavePersonalBestDeferred(stage, recordedGhost, false, float.MaxValue));
                if (Plugin.TimeTrialPBAutoUpload)
                    StartCoroutine(UploadIfWorldRecord(stage, recordedGhost));
                return false;
            }
            replacedExisting = _personalBestAtStartValid;
            StartCoroutine(SavePersonalBestDeferred(stage, recordedGhost, !_onlineRaceSessionActive, _personalBestAtStartValid ? _personalBestTimeAtStart : float.MaxValue));
            _personalBestAtStartValid = true;
            _personalBestTimeAtStart = recordedGhost.FinishTime;
            return true;
        }

        private System.Collections.IEnumerator SavePersonalBestDeferred(Stage stage, RevlineGhost ghost, bool uploadOnline, float previousBestTime)
        {
            var task = System.Threading.Tasks.Task.Run(() => RevlineGhostManager.SavePersonalBestFile(stage, ghost));
            while (!task.IsCompleted)
                yield return null;
            if (task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && task.Result != null)
            {
                RevlineGhostManager.RegisterSavedPersonalBest(task.Result, ghost);
                if (uploadOnline)
                {
                    RevlineGhostOnline.QueueUpload(stage, task.Result, ghost);
                    NotifyBeatenPackagedGhost(stage, "revette", "Revette", ghost.FinishTime, previousBestTime);
                    NotifyBeatenPackagedGhost(stage, "celine", "Celine", ghost.FinishTime, previousBestTime);
                    RevlineGhostManager.CheckGhostChallenges();
                }
            }
        }

        private System.Collections.IEnumerator UploadIfWorldRecord(Stage stage, RevlineGhost ghost)
        {
            var beatsRecord = false;
            yield return RevlineGhostOnline.CheckBeatsWorldRecord(stage, ghost.FinishTime, result => beatsRecord = result);
            if (!beatsRecord)
                yield break;
            var task = System.Threading.Tasks.Task.Run(() => RevlineGhostManager.SaveTempGhostFile(stage, ghost));
            while (!task.IsCompleted)
                yield return null;
            if (task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && task.Result != null)
                RevlineGhostOnline.QueueUpload(stage, task.Result, ghost);
        }

        private static readonly Dictionary<string, string[]> GemKartUnlocks = new Dictionary<string, string[]>
        {
            { "constructionsite.revette", new[] { "amber kart", "Amber" } },
            { "constructionsite.celine", new[] { "citrine kart", "Citrine" } },
            { "voidcircuit.revette", new[] { "obsidian kart", "Obsidian" } },
            { "voidcircuit.celine", new[] { "watermelon tourmaline kart", "Watermelon Tourmaline" } },
            { "reugendarx.revette", new[] { "lapis kart", "Lapis Lazuli" } },
            { "reugendarx.celine", new[] { "amethyst kart", "Amethyst" } },
            { "lavacrusher.revette", new[] { "topaz kart", "Topaz" } },
            { "lavacrusher.celine", new[] { "garnet kart", "Garnet" } },
            { "seaport.revette", new[] { "sapphire kart", "Sapphire" } },
            { "seaport.celine", new[] { "aquamarine kart", "Aquamarine" } },
            { "sealine.revette", new[] { "turquoise kart", "Turquoise" } },
            { "sealine.celine", new[] { "malachite kart", "Malachite" } }
        };

        private static void NotifyBeatenPackagedGhost(Stage stage, string suffix, string name, float finishTime, float previousBestTime)
        {
            if (!RevlineGhostManager.TryGetPackagedGhostTime(stage, suffix, out var ghostTime) || finishTime >= ghostTime || previousBestTime < ghostTime)
                return;
            var message = "You beat " + name + "'s time of " + FormatTime(ghostTime) + "!";
            var data = PlayerData.Instance;
            var trackKey = Revline.Plugin.TrackSelect.TrackSets.GetKey(RevlineGhostOnline.GetTrackInfo(stage).InternalName);
            if (data != null && GemKartUnlocks.TryGetValue(trackKey + "." + suffix, out var gemKart) && !data.IsKartUnlocked(gemKart[0]))
            {
                data.UnlockKart(gemKart[0]);
                message += "\nYou unlocked the " + gemKart[1] + " Gem Kart!";
            }
            RevlineAchievementNotification.Show(message);
        }
    }
}
