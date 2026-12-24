using System.Collections.Generic;

namespace Revline.Common
{
    public sealed class RevlineChallenge
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Description;
        public readonly int Rep;
        public readonly string Details;

        public RevlineChallenge(string id, string name, string description, int rep, string details = null)
        {
            Id = id;
            Name = name;
            Description = description;
            Rep = rep;
            Details = details;
        }
    }

    public static class RevlineChallenges
    {
        public const string MarkYourTerritory = "mark_your_territory";
        public const string OhItsHer = "oh_its_her";
        public const string RockThatShit = "rock_that_shit";
        public const string SisterlyLove = "sisterly_love";
        public const string WhereItStarted = "where_it_started";
        public const string RoboPostReserves = "robo_post_reserves";
        public const string SpinCycle = "spin_cycle";
        public const string NitroFueled = "nitro_fueled";
        public const string CrowdFavorite = "crowd_favorite";
        public const string EngineSwap = "engine_swap";
        public const string ColorMeImpressed = "color_me_impressed";
        public const string DownButNotOut = "down_but_not_out";
        public const string BoostPower = "boost_power";
        public const string ChainReaction = "chain_reaction";
        public const string FlowState = "flow_state";
        public const string TourDeTorque = "tour_de_torque";
        public const string TerminalVelocity = "terminal_velocity";
        public const string Speedster = "speedster";
        public const string SpeedKing = "speed_king";
        public const string SpeedDemon = "speed_demon";
        public const string RollingStart = "rolling_start";
        public const string BornToRace = "born_to_race";
        public const string MileageMonster = "mileage_monster";
        public const string DedicatedDriver = "dedicated_driver";
        public const string VictoryLap = "victory_lap";
        public const string TrackChampion = "track_champion";
        public const string TrophysMine = "trophys_mine";
        public const string MaximumVelocity = "maximum_velocity";
        public const string Pacifist = "pacifist";
        public const string SelfSabotage = "self_sabotage";
        public const string Denied = "denied";
        public const string KatamariReroll = "katamari_reroll";
        public const string PaintThinner = "paint_thinner";
        public const string NotAScratch = "not_a_scratch";
        public const string PowerUpParade = "power_up_parade";
        public const string MomentumMachine = "momentum_machine";
        public const string UpYourArsenal = "up_your_arsenal";
        public const string Bumboclaat = "bumboclaat";
        public const string RunningOnEmpty = "running_on_empty";
        public const string WinningStreak = "winning_streak";
        public const string BlueFireAllTheWay = "blue_fire_all_the_way";
        public const string MissileMischief = "missile_mischief";
        public const string HighAsAKite = "high_as_a_kite";
        public const string ShakeItOff = "shake_it_off";
        public const string Kartastrophe = "kartastrophe";
        public const string NoBoostNoProblem = "no_boost_no_problem";
        public const string SmokestackStumble = "smokestack_stumble";
        public const string MaybeThisTime = "maybe_this_time";
        public const string ThinkYoureFast = "think_youre_fast";
        public const string OkayYoureFast = "okay_youre_fast";
        public const string TwoSecPerSecond = "two_sec_per_second";
        public const string NoWeakShit = "no_weak_shit";
        private const string FluoriteKart = "fluorite kart";
        private const int TourDeTorqueTracks = 10;
        private const int PowerUpParadeItems = 7;
        private const int UpYourArsenalHits = 3;
        private const int WinningStreakWins = 3;
        private const int KartastropheHits = 5;
        private const int StreakMinimumRacers = 2;
        private static readonly string[] ChallengeKarts = { RevlineKartUnlocks.BronzeKart, RevlineKartUnlocks.SilverKart, RevlineKartUnlocks.GoldKart };
        private static readonly string[] ChallengeKartNames = { "Bronze Kart", "Silver Kart", "Gold Kart" };
        private static readonly int[] ChallengeKartPercents = { 33, 66, 100 };

        public static readonly RevlineChallenge[] All =
        {
            new RevlineChallenge(MarkYourTerritory, "Mark Your Territory", "Hit all graffiti spots in Vella City", 50, "Hit all graffiti spots in Vella City. You've hit {0:000}/{1:000}."),
            new RevlineChallenge(OhItsHer, "Familiar Faces", "Befriend Revette's sister", 50, "Find and speak with Celine throughout Vella City."),
            new RevlineChallenge(RockThatShit, "Rock That Shit", "Find the DJ in Vella City", 25, "Speak with the DJ in Vella after befriending Celine."),
            new RevlineChallenge(SisterlyLove, "Sisterly Love", "Complete the story", 50, "Speak with Celine in her hideout as Revette."),
            new RevlineChallenge(RoboPostReserves, "ROBO-Post Rush", "Open the ROBO-Post", 25, "Hit all five ROBO-Post mascots in a boost combo."),
            new RevlineChallenge(WhereItStarted, "Where It Started", "Open the old factory", 25, "Open the dilapidated factory in Vella City."),
            new RevlineChallenge(SpinCycle, "The Spin Cycle", "Spinout by failing a drift", 5, "Spinout by holding a drift inwards too long."),
            new RevlineChallenge(NitroFueled, "Nitro-Fueled!", "Get a full tank of reserves", 5, "Get a full rank of reserves by doing powerslides."),
            new RevlineChallenge(CrowdFavorite, "Crowd Favorite", "Do 3 perfect powerslide boosts", 5, "Do 3 perfect powerslides in a row!"), //You'll hear a chime if done correctly!
            new RevlineChallenge(EngineSwap, "Engine Swap", "Change your engine type", 5, "Change your engine in the customization menu!"),
            new RevlineChallenge(ColorMeImpressed, "Paint-O-Rama 3000", "Change your favorite color", 5, "Choose your favorite color in the customization menu!"),
            new RevlineChallenge(DownButNotOut, "Down But Not Out", "Do a recovery boost", 5, "Do a recovery boost by pressing both bumpers right before landing!"),
            new RevlineChallenge(BoostPower, "Boost Power!", "Get a x50 boost combo", 5, "Get a total of x50 boosts in a single combo."),
            new RevlineChallenge(ChainReaction, "Chain Reaction", "Get a x100 boost combo", 10, "Get a total of x100 boosts in a single combo."),
            new RevlineChallenge(FlowState, "Flow State", "Get a x250 boost combo", 30, "Get a total of x250 boosts in a single combo."),
            new RevlineChallenge(TourDeTorque, "Tour de Torque", "Visit " + TourDeTorqueTracks + " tracks", 5, "Visit " + TourDeTorqueTracks + " tracks!"),
            new RevlineChallenge(TerminalVelocity, "Terminal Velocity", "Fastfall off a jump", 5, "Hop off a ramp, then hit both bumpers to fast fall!"),
            new RevlineChallenge(Speedster, "Speedster", "Get 10,000 total boosts", 10, "Get a cumulative total of 10,000 total boosts."),
            new RevlineChallenge(SpeedKing, "Speed King", "Get 25,000 total boosts", 25, "Get a cumulative total of 25,000 total boosts."),
            new RevlineChallenge(SpeedDemon, "Speed Demon", "Get 50,000 total boosts", 50, "Get a cumulative total of 50,000 total boosts."),
            new RevlineChallenge(RollingStart, "Rolling Staaart!", "Get a starting line boost", 5, "Get a starting line boost by revving up your engine!"),
            new RevlineChallenge(BornToRace, "Born to Race", "Play x50 races", 5, "Finish 50 total online races!"),
            new RevlineChallenge(MileageMonster, "Mileage Monster", "Play x100 races", 10, "Finish 100 total online races!"),
            new RevlineChallenge(DedicatedDriver, "Dedicated Driver", "Play x250 races", 20, "Finish 250 total online races!"),
            new RevlineChallenge(VictoryLap, "Victory Lap", "Play x500 races", 30, "Finish 500 total online races!"),
            new RevlineChallenge(TrackChampion, "Track Champion", "Win x50 races", 10, "Win 50 total online races!"),
            new RevlineChallenge(TrophysMine, "The Trophy's Mine!", "Win x100 races", 20, "Win 100 total online races!"),
            new RevlineChallenge(MaximumVelocity, "Maximum Velocity!", "Get 10x boost charges in a race", 5, "Get 10x boost charges during a race."),
            new RevlineChallenge(Pacifist, "Pacifist", "Win a race without using items", 5, "With a race without using any items from a box."),
            new RevlineChallenge(SelfSabotage, "Self Sabotage", "Hit yourself with an item", 5, "Hit yourself with your own item. Dummy."),
            new RevlineChallenge(Denied, "DENIED!", "Block an item with shield", 5, "Prevent yourself from taking damage."),
            new RevlineChallenge(KatamariReroll, "Katamari Reroll", "Break an item box with an item", 5, "Use a projectile item to break an item box open."),
            new RevlineChallenge(PaintThinner, "Paint Thinner", "Get rid of spraypaint early", 5, "Hit a perfect powerslide boost or boost pad and lose the spraypaint early."),
            new RevlineChallenge(NotAScratch, "Not a Scratch", "Complete a race without damage", 5, "Finish a race without damage or falling off the track."),
            new RevlineChallenge(PowerUpParade, "Power-Up Parade", "Use " + PowerUpParadeItems + " items in a race", 5, "Use " + PowerUpParadeItems + " different items in a race."),
            new RevlineChallenge(MomentumMachine, "Momentum Machine", "Finish a race without bonks", 5, "Finish a race without hitting a wall at a high speed."),
            new RevlineChallenge(UpYourArsenal, "Up Your Arsenal", "Hit 3x racers in a race", 5, "Hit racers with three (or more) items during a race."),
            new RevlineChallenge(Bumboclaat, "Bumboclaat!", "Hit a racer with DJ's mask", 5, "Hit another racer with the DJ's mask."),
            new RevlineChallenge(RunningOnEmpty, "Running on Empty", "Win without boost charges", 5, "Win a race without collecting a single boost charge."),
            new RevlineChallenge(WinningStreak, "Winning Streak", "Win 3 consecutive races", 5, "Win 3 consecutive online races."),
            new RevlineChallenge(BlueFireAllTheWay, "The Blue Fire Way", "Complete a race with USF", 5, "Complete a race holding USF speeds from Lap 1."),
            new RevlineChallenge(MissileMischief, "Missile Mischief", "Hit a racer with a missile", 5, "Hit another racer with a missile. BOOM!!"),
            new RevlineChallenge(HighAsAKite, "High as a Kite", "Win a race while airborne", 5, "Win a race while jumping over the finish line."),
            new RevlineChallenge(ShakeItOff, "Shake it off!", "Shake off a boombox", 5, "Shake off a boombox by hopping repeatedly."),
            new RevlineChallenge(Kartastrophe, "Kartastrophe", "Win a race after 5 hits", 5, "Win a race after taking a total of 5 hits or falls."),
            new RevlineChallenge(NoBoostNoProblem, "Lemme Go Boostless", "Win without powerslide boosts", 5, "Win a race without using any powerslide boosts."),
            new RevlineChallenge(SmokestackStumble, "Smokestack Stumble", "Fall into the smokestack", 5, "Fall in. What did you think would happen?"),
            new RevlineChallenge(MaybeThisTime, "Maybe This Time", "x100 Time Trial Attempts", 5, "Play a total of 100 Time Trial attempts. You got this!"),
            new RevlineChallenge(ThinkYoureFast, "Think You're Fast?", "Beat a Revette Ghost", 10, "Beat one of Revette's ghost times in Time Trial mode."),
            new RevlineChallenge(OkayYoureFast, "Okay. You're Fast", "Beat a Celine Ghost", 25, "Beat one of Celine's ghost times in Time Trial mode."),
            new RevlineChallenge(TwoSecPerSecond, "2-Sec Per Second", "Beat all Revette ghosts", 50, "Beat all of Revette's ghost times in Time Trial mode."),
            new RevlineChallenge(NoWeakShit, "No Weak Shit", "Beat all Celine ghosts", 99, "Beat all of Celine's ghost times in Time Trial mode.")
        };

        private static bool _raceActive;
        private static bool _raceItemsEnabled;
        private static int _raceDamageCount;
        private static bool _raceItemUsed;
        private static bool _raceBonked;
        private static int _raceRacerHits;
        private static bool _raceBoostChargeCollected;
        private static bool _racePowerSlideBoosted;
        private static int _raceUltraFire;
        private static bool _raceFinishAirborne;
        private static int _raceRacers;
        private static int _winStreak;
        private static readonly HashSet<int> _raceItems = new HashSet<int>();

        public static int CompletedCount
        {
            get
            {
                var data = PlayerData.Instance;
                if (data == null)
                    return 0;
                var count = 0;
                for (var i = 0; i < All.Length; i++)
                {
                    if (data.IsChallengeCompleted(All[i].Id))
                        count++;
                }
                return count;
            }
        }

        public static string GetDetails(RevlineChallenge challenge)
        {
            if (string.IsNullOrEmpty(challenge.Details))
                return challenge.Description;
            if (challenge.Id != MarkYourTerritory)
                return challenge.Details;
            var data = PlayerData.Instance;
            return string.Format(challenge.Details, data != null ? data.VellaGraffitiRep : 0, data != null ? data.VellaGraffitiTotal : 0);
        }

        public static int MaxRep
        {
            get
            {
                var total = 0;
                for (var i = 0; i < All.Length; i++)
                    total += All[i].Rep;
                return total;
            }
        }

        public static int CompletedPercent => All.Length == 0 ? 0 : CompletedCount * 100 / All.Length;

        public static void RecordTrackVisit(string track)
        {
            var data = PlayerData.Instance;
            if (data == null || string.IsNullOrEmpty(track))
                return;
            data.VisitTrack(track);
            if (data.VisitedTrackCount >= TourDeTorqueTracks)
                Complete(TourDeTorque);
        }

        public static void CheckStats()
        {
            var data = PlayerData.Instance;
            if (data == null)
                return;
            if (data.Boosts >= 10000)
                Complete(Speedster);
            if (data.Boosts >= 25000)
                Complete(SpeedKing);
            if (data.Boosts >= 50000)
                Complete(SpeedDemon);
            if (data.TotalRaces >= 50)
                Complete(BornToRace);
            if (data.TotalRaces >= 100)
                Complete(MileageMonster);
            if (data.TotalRaces >= 250)
                Complete(DedicatedDriver);
            if (data.TotalRaces >= 500)
                Complete(VictoryLap);
            if (data.RacesWon >= 50)
                Complete(TrackChampion);
            if (data.RacesWon >= 100)
                Complete(TrophysMine);
            if (data.TimeTrials >= 100)
                Complete(MaybeThisTime);
        }

        public static void BeginRace(int racers)
        {
            _raceActive = true;
            _raceItemsEnabled = CarController.OnlineRaceItemsEnabled;
            _raceDamageCount = 0;
            _raceItemUsed = false;
            _raceItems.Clear();
            _raceBonked = false;
            _raceRacerHits = 0;
            _raceBoostChargeCollected = false;
            _racePowerSlideBoosted = false;
            _raceUltraFire = 0;
            _raceFinishAirborne = false;
            _raceRacers = racers;
        }

        public static void EndRace()
        {
            if (_raceActive && _raceRacers >= StreakMinimumRacers)
                _winStreak = 0;
            _raceActive = false;
        }

        public static void RecordRaceDamage()
        {
            if (_raceActive)
                _raceDamageCount++;
        }

        public static void RecordRaceBonk()
        {
            if (_raceActive)
                _raceBonked = true;
        }

        public static void RecordRacerHit()
        {
            if (_raceActive && ++_raceRacerHits >= UpYourArsenalHits)
                Complete(UpYourArsenal);
        }

        public static void RecordBoostChargeCollected()
        {
            if (_raceActive)
                _raceBoostChargeCollected = true;
        }

        public static void RecordPowerSlideBoost(DrivableCar car)
        {
            if (_raceActive && CarController.Instance != null && CarController.Instance.CurrentCar == car)
                _racePowerSlideBoosted = true;
        }

        public static void UpdateRace(bool ultraSacredFire, bool firstLap)
        {
            if (!_raceActive)
                return;
            if (_raceUltraFire == 0 && ultraSacredFire && firstLap)
                _raceUltraFire = 1;
            else if (_raceUltraFire == 1 && !ultraSacredFire)
                _raceUltraFire = -1;
        }

        public static void RecordItemUsed(int item)
        {
            if (!_raceActive)
                return;
            _raceItemUsed = true;
            if (_raceItems.Add(item) && _raceItems.Count >= PowerUpParadeItems)
                Complete(PowerUpParade);
        }

        public static void FinishRace(DrivableCar car)
        {
            if (!_raceActive || car == null)
                return;
            UpdateRace(car.UltraSacredFireActive, false);
            _raceActive = false;
            _raceFinishAirborne = car.AllWheelsOffGround;
            if (_raceDamageCount == 0)
                Complete(NotAScratch);
            if (!_raceBonked)
                Complete(MomentumMachine);
            if (_raceUltraFire == 1)
                Complete(BlueFireAllTheWay);
        }

        public static void RecordRaceWin()
        {
            if (_raceItemsEnabled && !_raceItemUsed)
                Complete(Pacifist);
            if (!_raceBoostChargeCollected)
                Complete(RunningOnEmpty);
            if (_raceDamageCount >= KartastropheHits)
                Complete(Kartastrophe);
            if (_raceRacers < StreakMinimumRacers)
                return;
            if (_raceFinishAirborne)
                Complete(HighAsAKite);
            if (!_racePowerSlideBoosted)
                Complete(NoBoostNoProblem);
            if (++_winStreak >= WinningStreakWins)
                Complete(WinningStreak);
        }

        public static void RecordRaceLoss()
        {
            if (_raceRacers >= StreakMinimumRacers)
                _winStreak = 0;
        }

        public static void Complete(DrivableCar car, string id)
        {
            if (car == null || CarController.Instance == null || CarController.Instance.CurrentCar != car)
                return;
            Complete(id);
        }

        public static void Complete(string id)
        {
            var data = PlayerData.Instance;
            if (data == null || data.IsChallengeCompleted(id))
                return;
            RevlineChallenge challenge = null;
            for (var i = 0; i < All.Length; i++)
            {
                if (All[i].Id == id)
                {
                    challenge = All[i];
                    break;
                }
            }
            if (challenge == null)
                return;
            data.CompleteChallenge(challenge.Id, challenge.Rep);
            string crew = null;
            var message = "+" + challenge.Rep + " REP - " + challenge.Name;
            if (id == ThinkYoureFast)
            {
                data.RevetteUnlocked = true;
                data.UnlockKart(RevlineKartUnlocks.RevetteKart);
                // crew = "You beat all of Revette's Time Trial Ghosts!\nRevette has joined your crew!";
                crew = "You beat Revette's Time Trial Ghost!\nRevette has joined your crew!";
            }
            else if (id == OkayYoureFast)
            {
                data.EvilRevetteUnlocked = true;
                data.UnlockKart(RevlineKartUnlocks.CelineKart);
                // crew = "You beat all of Celine's Time Trial Ghosts!\nCeline has joined your crew!";
                crew = "You beat Celine's Time Trial Ghost!\nCeline has joined your crew!";
            }
            else if (id == MarkYourTerritory)
            {
                data.UnlockKart(FluoriteKart);
                message += "\nYou unlocked the Fluorite Gem Kart!";
            }
#if PLUGIN
            RevlineAchievementNotification.Show(message);
            if (crew != null)
                RevlineAchievementNotification.Show(crew);
#endif
            var percent = CompletedPercent;
            for (var i = 0; i < ChallengeKarts.Length; i++)
            {
                if (percent < ChallengeKartPercents[i] || data.IsKartUnlocked(ChallengeKarts[i]))
                    continue;
                data.UnlockKart(ChallengeKarts[i]);
#if PLUGIN
                RevlineAchievementNotification.Show("You've completed " + ChallengeKartPercents[i] + "% of challenges!\nYou unlocked the <color=#ffd700>" + ChallengeKartNames[i] + "</color>!");
#endif
            }
#if PLUGIN
            data.Save();
#endif
        }
    }
}
