using Reptile;
using Reptile.Phone;
using Revline.AllCityNetwork;
using Revline.Common;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Revline.Plugin
{
    internal class RevetteEmailMessage : EmailMessage
    {
        public UnlockableSaveData SaveData;
        public bool Evil;
    }

    internal static class RevetteMessages
    {
        internal const string SenderName = "Revette";
        internal const string EvilSenderName = "Celine";
        private const string EvilIdPrefix = "revline.evilrevette.";
        private const float WelcomeOnFootDelay = 3f;
        private const float MessageOnFootDelay = 5f;
        private const int RacesPerHint = 5;
        private const string RevetteTimeTrialsFlag = "revette.timetrials.text";
        private const string CelineTimeTrialsFlag = "celine.timetrials.text";

        private struct Definition
        {
            public string Id;
            public string Subject;
            public string[] Pages;

            public Definition(string id, string subject, params string[] pages)
            {
                Id = id;
                Subject = subject;
                Pages = pages;
            }
        }

        private static readonly Definition Welcome = new Definition(
            "revline.revette.welcome",
            "Help!!",
            "Heyyyy!! The DJ gave me your number.",
            "Could you help me real quick? I crashed up here and my kart is totally busted...",
            "I've been <color=\"yellow\">hiding out</color> waiting for the DJ to get back but he isn't frickin answering my calls.");

        private static readonly Definition Introduction = new Definition(
            "revline.revette.introduction",
            "Revline",
            "I connected you to Revline!",
            "You can join races and stuff through the <color=\"yellow\">Revline app</color> now.",
            "Just press <color=\"yellow\">select</color> or <color=\"yellow\">backspace</color> if you ever wanna open it.",
            "Hey, do you wanna go to <color=\"yellow\">Vella City</color>?",
            "It's the spot where all the other Revline racers hang out.",
            "Come back and talk to me, I'll show you where it is!");

            // add pit stop to taxi location, she'll take you there 1st time

            // "Hey, do you wanna learn how to race?",
            // "Come back and talk to me if you want a tutorial on how to drive a kart super fast!");
            // "If you ever need any tips, text me!");

        private static readonly Definition RevetteTimeTrials = new Definition(
            "revline.revette.timetrials",
            "Time trials",
            "Hey, have you been doing your time trials?",
            "Celine always used to do a lot of those!",
            "Show me some good times and maybe we can hit the track together!");

        private static readonly Definition CelineTimeTrials = new Definition(
            "revline.evilrevette.timetrials",
            "Thanks",
            "Hey, I appreciate you finding me.",
            "I'm going to do some <color=\"yellow\">time trials</color> to clear my head.",
            "...As if it's not clear enough.",
            "Maybe I'll see your name on the leaderboards.",
            "I'd like to join your crew and race with you sometime.");

        private static readonly Definition AprilFools = new Definition(
            "revline.revette.aprilfools",
            "Heads up!!",
            "You know what day it is, right?",
            "You might notice some weird stuff today.");

        private static readonly Definition Banana = new Definition(
            "revline.revette.banana",
            "Wrong game?",
            "Wrong game!!");

        private static readonly Definition[] RaceHints =
        {
            new Definition(
                "revline.revette.race.rampjump",
                "Ramp jumps",
                "Hey! You can press a bumper on your controller to jump while in your kart.",
                "If you jump off a high enough ramp, you get extra speed when you land.",
                "The bigger the jump, the bigger the reward!"),
            new Definition(
                "revline.revette.race.powerslide",
                "Power sliding",
                "Didya know? You can get a boost by <color=\"yellow\">power sliding</color>!",
                "To power slide, hit a bumper to hop, then hit the other one",
                "when you see <color=\"yellow\">dark smoke</color> coming out of your kart!"),
            new Definition(
                "revline.revette.race.engine",
                "Engines",
                "Not your speed? Try a different engine from the Revline app!",
                "Some engines are faster than others, while some handle corners better.",
                "Each engine changes how your kart feels!"),
            new Definition(
                "revline.revette.race.items",
                "Items",
                "Items can determine who wins or loses a race, so you gotta use them!",
                "You can find them all over race tracks. Run into them to break them open.",
                "You can even get items faster if you <color=\"yellow\">tap the item button</color> quickly!"),
            new Definition(
                "revline.revette.race.startboost",
                "Starting boost",
                "Wanna rocket off the starting line as soon as the race begins?",
                "Hold down the gas and rev up your engine! There's a catch, though.",
                "When you see dark smoke come out of your kart, STOP holding the gas for a sec!",
                "When the dark smoke goes away, hit the gas again, and you'll rev up even more than before!",
                "The more you rev up your engine, the more boost you'll get!"),
            new Definition(
                "revline.revette.race.chainboosts",
                "Chain boosts",
                "You can chain up to three power slide boosts!",
                "THREE!! That's three whole speed boosts!!",
                "Each will make your kart go a little faster, too."),
            new Definition(
                "revline.evilrevette.race.boostcharges",
                "Boost charges",
                "If you collect 10 boost capsules, your kart will go even faster!",
                "Each boost you get will go a little further, too."),
            new Definition(
                "revline.revette.race.recoveryboost",
                "Recovery boost",
                "If you ever fall off the track, the DJ will send his mask to come save you.",
                "When it drops you, <color=\"yellow\">press both bumpers</color> the second you hit the ground!",
                "If you time it right, you'll get a boost!"),
            new Definition(
                "revline.evilrevette.race.boombox",
                "Boombox",
                "The oldheads rigged their radios with explosives and they're deadly...",
                "If you ever run into a boombox, Shake it off ASAP!!",
                "When one's on your head, <color=\"yellow\">hop as fast as you can</color> and it'll fly off.",
                "The oldheads are friggin crazy, dude..."),
            new Definition(
                "revline.revette.race.itemthrow",
                "Throwing items",
                "Didya know you can throw items ahead of you?",
                "It's true! All you gotta do is hold forward when you hit the item button.",
                "Some items you can throw backwards, too!"),
            new Definition(
                "revline.revette.race.fastfall",
                "Fastfall",
                "If you ever need to get back to the ground quickly during a race,",
                "you can make your kart SLAM back down onto the track with a fastfall!",
                "To do a fast fall, hop off a ramp, then <color=\"yellow\">press both bumpers</color> at the same time!"),
            new Definition(
                "revline.revette.race.superboost",
                "Super boost",
                "Sometimes, you can find a golden boost pack in an item box.",
                "If you see one of these, you can boost as many times as you want for seven seconds!"),
            new Definition(
                "revline.revette.race.airbrake",
                "Air brake",
                "I've heard if you brake hard enough, you can turn sharper.",
                "You can even turn sharply when you brake mid-air! Crazy, right?"),
            new Definition(
                "revline.evilrevette.race.spraypaint",
                "Spray paint",
                "Spraying cops with paint is cool, it totally messes with their vision.",
                "If you ever get hit by spray paint, you can lose it with a boost pad.",
                "No boost pads around? You can lose it if you time a perfect power slide, too."),
            new Definition(
                "revline.evilrevette.race.dotball",
                "DOT EXE heads",
                "The DOT EXE crew upgrades their bodies a lot, so the Prince gets lots of spare heads...",
                "Lucky for you, you can use them as projectiles to hit other karts!",
                "Huh? It's weird to throw people's heads? It's not weird, you're making it weird!"),
            new Definition(
                "revline.evilrevette.race.uturn",
                "U-Turns",
                "You know what air braking is, right? Yeah?",
                "Try it sometime and hold DOWN while you do it!",
                "Instead of turning in the air, your kart will redirect it's momentum on a dime.")
            
            // camera settings

            /*
            new Definition(
                "revline.revette.kart.exit",
                "Back on your feet",
                "to hop out of your kart, hold both bumpers and triggers!!"),
            */
        };

        private static readonly Definition[] RewardHints =
        {

            new Definition(
                "revline.revette.reward.contributor",
                "Thank you!!",
                "Thank you so much for contributing to Revline!!",
                "This project would not be what it is without you.",
                "Check your kart options, you recieved a special Contributor Kart!")

            // rewards here
        };

        private static readonly Definition DebugMessage = new Definition(
            "revline.revette.debug",
            "Polar Seals",
            "what the fuck did you just fucking say about me you little bitch?");

        private static readonly Dictionary<string, RevetteEmailMessage> _messages = new Dictionary<string, RevetteEmailMessage>();
        private static readonly List<EmailMessage> _received = new List<EmailMessage>();
        private static bool _loaded;
        private static bool _hasPending;
        private static Definition _pending;
        private static float _pendingDelay;
        private static float _onFootTime;
        private static bool _avatarResolved;
        private static Sprite _avatar;
        private static bool _evilAvatarResolved;
        private static Sprite _evilAvatar;

        internal static List<EmailMessage> Received
        {
            get
            {
                LoadMessages();
                return _received;
            }
        }

        internal static Sprite Avatar
        {
            get
            {
                if (!_avatarResolved)
                    ResolveAvatar();
                return _avatar;
            }
        }

        internal static string GetSenderName(RevetteEmailMessage message)
        {
            return message != null && message.Evil ? EvilSenderName : SenderName;
        }

        internal static Sprite GetAvatar(RevetteEmailMessage message)
        {
            if (message == null || !message.Evil)
                return Avatar;
            if (!_evilAvatarResolved)
                ResolveEvilAvatar();
            return _evilAvatar != null ? _evilAvatar : Avatar;
        }

        internal static void Initialize(string directory)
        {
            StageManager.OnStagePostInitialization += OnStagePostInitialization;
            RefreshPending();
        }

        internal static void Update()
        {
            if (!_hasPending && CarController.BananaCodeEntered && PlayerData.Instance != null && PlayerData.Instance.HasRevetteMessage(Welcome.Id) && !PlayerData.Instance.HasRevetteMessage(Banana.Id))
                RefreshPending();
            if (!_hasPending)
                return;
            if (!CanDeliver())
            {
                _onFootTime = 0f;
                return;
            }
            _onFootTime += Time.deltaTime;
            if (_onFootTime < _pendingDelay)
                return;
            _onFootTime = 0f;
            if (Send(_pending, true))
                RefreshPending();
            else
                _pendingDelay = Mathf.Max(_pendingDelay, 2f);
        }

        internal static void QueueIntroduction()
        {
            if (PlayerData.Instance == null || PlayerData.Instance.HasRevetteMessage(Introduction.Id))
                return;
            SetPending(Introduction, 0f);
            if (CanDeliver() && Send(Introduction, true))
                RefreshPending();
        }

        internal static void QueueContributorReward()
        {
            RefreshPending();
        }

        internal static void QueueStoryMessage()
        {
            RefreshPending();
        }

        internal static void SendDebug()
        {
            Send(DebugMessage, false);
        }

        internal static void SetSeen(RevetteEmailMessage message, bool seen)
        {
            if (message.Uid != DebugMessage.Id && PlayerData.Instance != null)
                PlayerData.Instance.SetRevetteMessageSeen(message.Uid, seen);
        }

        private static void OnStagePostInitialization()
        {
            _onFootTime = 0f;
        }

        internal static void RecordRace()
        {
            if (PlayerData.Instance == null)
                return;
            if (!_hasPending && HasSeenLatest())
                PlayerData.Instance.RecordRevetteRace();
            RefreshPending();
        }

        private static bool HasSeenLatest()
        {
            for (var i = 0; i < RaceHints.Length; i++)
            {
                if (PlayerData.Instance.HasRevetteMessage(RaceHints[i].Id) || IsLocked(RaceHints[i]))
                    continue;
                var latest = Welcome.Id;
                for (var j = i - 1; j >= 0; j--)
                {
                    if (PlayerData.Instance.HasRevetteMessage(RaceHints[j].Id))
                    {
                        latest = RaceHints[j].Id;
                        break;
                    }
                }
                return PlayerData.Instance.HasSeenRevetteMessage(latest);
            }
            return false;
        }

        private static bool IsLocked(Definition definition)
        {
            return definition.Id.StartsWith(EvilIdPrefix, System.StringComparison.Ordinal) && !PlayerData.Instance.IsChallengeCompleted(RevlineChallenges.OhItsHer);
        }

        private static void RefreshPending()
        {
            _hasPending = false;
            _onFootTime = 0f;
            if (PlayerData.Instance == null)
                return;
            if (PlayerData.Instance.RevetteState >= 1 && !PlayerData.Instance.HasRevetteMessage(Introduction.Id))
            {
                SetPending(Introduction, 0f);
                return;
            }
            if (!PlayerData.Instance.HasRevetteMessage(Welcome.Id))
            {
                SetPending(Welcome, WelcomeOnFootDelay);
                return;
            }
            if (PlayerData.Instance.IsKartUnlocked(RevlineKartUnlocks.ContributorKart) && !PlayerData.Instance.HasRevetteMessage(RewardHints[0].Id))
            {
                SetPending(RewardHints[0], MessageOnFootDelay);
                return;
            }
            if (CarController.BananaCodeEntered && !PlayerData.Instance.HasRevetteMessage(Banana.Id))
            {
                SetPending(Banana, MessageOnFootDelay);
                return;
            }
            if (PlayerData.Instance.HasStoryFlag(RevetteTimeTrialsFlag) && !PlayerData.Instance.HasRevetteMessage(RevetteTimeTrials.Id))
            {
                SetPending(RevetteTimeTrials, MessageOnFootDelay);
                return;
            }
            if (PlayerData.Instance.HasStoryFlag(CelineTimeTrialsFlag) && !PlayerData.Instance.HasRevetteMessage(CelineTimeTrials.Id))
            {
                SetPending(CelineTimeTrials, MessageOnFootDelay);
                return;
            }
            var now = System.DateTime.Now;
            if (now.Month == 4 && now.Day == 1 && !PlayerData.Instance.HasRevetteMessage(AprilFools.Id))
            {
                SetPending(AprilFools, MessageOnFootDelay);
                return;
            }
            var races = PlayerData.Instance.RevetteRaces;
            for (var i = 0; i < RaceHints.Length; i++)
            {
                if (PlayerData.Instance.HasRevetteMessage(RaceHints[i].Id) || IsLocked(RaceHints[i]))
                    continue;
                if (races >= RacesPerHint)
                    SetPending(RaceHints[i], MessageOnFootDelay);
                return;
            }
        }

        private static void SetPending(Definition definition, float delay)
        {
            _pending = definition;
            _pendingDelay = delay;
            _hasPending = true;
        }

        internal static bool CanDeliver()
        {
            if (CarController.TimeTrialActive || CarController.OnlineRaceActive || TimeTrialManager.ApiActive)
                return false;
            var quickRace = QuickRaceManager.Instance;
            if ((quickRace != null && (quickRace.IsActive || quickRace.IsShowingPrompt)) || QuickRaceManager.IsWaiting)
                return false;
            if (RevlineYesNoNotification.IsShowing || (Core.Instance != null && Core.Instance.UIManager != null && Core.Instance.UIManager.IsShowingNotification))
                return false;
            var controller = CarController.Instance;
            if (controller != null && controller.CurrentCar != null)
                return false;
            if (WorldHandler.instance == null || WorldHandler.instance.GetCurrentPlayer() == null)
                return false;
            var manager = OnlineRaceManager.Instance;
            return manager == null || !manager.InAnyLobby;
        }

        private static bool Send(Definition definition, bool persistent)
        {
            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            var phone = player != null ? player.phone : null;
            if (phone == null)
                return false;
            var emailApp = phone.GetAppInstance<AppEmail>();
            if (emailApp == null)
                return false;

            LoadMessages();
            var message = GetMessage(definition);
            try
            {
                phone.PushNotification(emailApp, GetSenderName(message), message);
            }
            catch (System.Exception exception)
            {
                UnityEngine.Debug.LogWarning("Revette message delivery failed: " + exception);
                return false;
            }
            if (persistent)
            {
                PlayerData.Instance.AddRevetteMessage(definition.Id);
                if (definition.Id != RewardHints[0].Id)
                    PlayerData.Instance.ResetRevetteRaces();
            }
            message.SaveData.HasSeen = false;
            SetSeen(message, false);
            if (persistent && definition.Id == RewardHints[0].Id)
                PlayerData.Instance.SaveIfDirty();
            _received.Remove(message);
            _received.Add(message);
            return true;
        }

        private static void LoadMessages()
        {
            if (_loaded || PlayerData.Instance == null)
                return;
            _loaded = true;
            var ids = PlayerData.Instance.RevetteMessages;
            for (var i = 0; i < ids.Count; i++)
            {
                Definition definition;
                if (TryGetDefinition(ids[i], out definition))
                    _received.Add(GetMessage(definition));
            }
        }

        private static bool TryGetDefinition(string id, out Definition definition)
        {
            if (Welcome.Id == id)
            {
                definition = Welcome;
                return true;
            }
            if (Introduction.Id == id)
            {
                definition = Introduction;
                return true;
            }
            if (RevetteTimeTrials.Id == id)
            {
                definition = RevetteTimeTrials;
                return true;
            }
            if (CelineTimeTrials.Id == id)
            {
                definition = CelineTimeTrials;
                return true;
            }
            if (AprilFools.Id == id)
            {
                definition = AprilFools;
                return true;
            }
            if (Banana.Id == id)
            {
                definition = Banana;
                return true;
            }
            for (var i = 0; i < RaceHints.Length; i++)
            {
                if (RaceHints[i].Id == id)
                {
                    definition = RaceHints[i];
                    return true;
                }
            }
            for (var i = 0; i < RewardHints.Length; i++)
            {
                if (RewardHints[i].Id == id)
                {
                    definition = RewardHints[i];
                    return true;
                }
            }
            definition = default(Definition);
            return false;
        }

        private static RevetteEmailMessage GetMessage(Definition definition)
        {
            RevetteEmailMessage message;
            if (_messages.TryGetValue(definition.Id, out message) && message != null)
                return message;

            message = ScriptableObject.CreateInstance<RevetteEmailMessage>();
            message.name = definition.Id;
            message.hideFlags = HideFlags.DontUnloadUnusedAsset;
            message.Uid = definition.Id;
            message.Evil = definition.Id.StartsWith(EvilIdPrefix, System.StringComparison.Ordinal);
            message.characterNameIDOfSender = 0;
            message.subject = definition.Subject;
            message.message = definition.Pages;
            message.SaveData = new UnlockableSaveData(definition.Id);
            message.SaveData.HasSeen = PlayerData.Instance != null && PlayerData.Instance.HasSeenRevetteMessage(definition.Id);
            message.SaveData.IsUnlocked = true;
            _messages[definition.Id] = message;
            return message;
        }

        private static void ResolveAvatar()
        {
            _avatarResolved = true;
            _avatar = LoadAvatar("email-revette.png", "Revette Avatar");
        }

        private static void ResolveEvilAvatar()
        {
            _evilAvatarResolved = true;
            _evilAvatar = LoadAvatar("email-evilrevette.png", "Evil Revette Avatar");
        }

        private static Sprite LoadAvatar(string fileName, string name)
        {
            var texture = RevlineCommonAssets.GetTexture(fileName);
            if (texture == null)
                return null;

            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sprite;
        }
    }
}
