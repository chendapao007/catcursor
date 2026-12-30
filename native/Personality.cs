using System;
using System.Globalization;

namespace CatCursorLite
{
    sealed class PersonalityProfile
    {
        public readonly string Key;
        public readonly string Name;
        public readonly string Summary;
        public readonly bool Pettable;
        // Baseline: Energy, Curiosity, Excitement, Affection, Sleepiness (0..100).
        public readonly int[] Base;
        public readonly string[] Favorites;

        public PersonalityProfile(string key, string name, string summary, bool pettable, int e, int c, int x, int a, int s,
            string fav1, string fav2, string fav3)
        {
            Key = key;
            Name = name;
            Summary = summary;
            Pettable = pettable;
            Base = new int[] { e, c, x, a, s };
            Favorites = new string[] { fav1, fav2, fav3 };
        }
    }

    sealed class MoodPreset
    {
        public readonly string Name;
        public readonly string Value;

        public MoodPreset(string name, string value)
        {
            Name = name;
            Value = value;
        }
    }

    // Native mood & personality system, ported from web/life.js and TrayContext.
    // Five psychological dimensions (Energy, Curiosity, Excitement, Affection, Sleepiness)
    // dynamically evolve in "auto" mode or stay pinned to presets / custom sliders.
    sealed partial class Motion
    {
        public static readonly PersonalityProfile[] Personalities = {
            new PersonalityProfile("hunter",   "酷黑猎手（默认）", "躲手 · 爱伏击、洗脸、伸懒腰", false, 62, 85, 34, 24, 24, "hunt",   "wash",    "stretch"),
            new PersonalityProfile("lazy",     "慵懒干饭猫",       "可撸 · 爱打哈欠、揣手、做小梦", true,  38, 45, 24, 64, 65, "yawn",   "loaf",    "dream"),
            new PersonalityProfile("clingy",   "黏人小甜猫",       "可撸 · 爱蹭鼠标、踩奶、揣手",   true,  44, 58, 31, 94, 39, "rub",    "knead",   "loaf"),
            new PersonalityProfile("chatty",   "话痨社交猫",       "可撸 · 爱喵喵叫、蹭鼠标、狩猎", true,  79, 78, 62, 74, 16, "talk",   "rub",     "hunt"),
            new PersonalityProfile("hyper",    "元气跑酷猫",       "躲手 · 爱扑跳、伸懒腰、追尾巴", false, 94, 80, 70, 46, 12, "pounce", "stretch", "chase"),
            new PersonalityProfile("mischief", "调皮翻肚猫",       "躲手 · 爱翻肚皮、追尾巴、踩奶", false, 80, 73, 77, 66, 26, "belly",  "chase",   "knead"),
            new PersonalityProfile("curious",  "好奇观察家",       "躲手 · 爱追尾巴、洗脸、狩猎",   false, 75, 94, 57, 57, 22, "chase",  "wash",    "hunt"),
            new PersonalityProfile("gentle",   "佛系揣手猫",       "可撸 · 爱揣手、洗脸、打哈欠",   true,  43, 49, 22, 51, 44, "loaf",   "wash",    "yawn")
        };

        public static readonly MoodPreset[] MoodPresets = {
            new MoodPreset("自动变化", "auto"),
            new MoodPreset("精力充沛", "95,65,82,40,5"),
            new MoodPreset("好奇",     "68,93,42,35,22"),
            new MoodPreset("撒娇",     "52,45,33,93,26"),
            new MoodPreset("犯困",     "26,30,16,65,86")
        };

        PersonalityProfile personality = Personalities[0];
        string moodMode = "auto";
        readonly double[] moodLevels = { .62, .85, .34, .24, .24 };
        double moodSpeed, moodTravel;
        bool signaturePending = true;

        public string PersonalityKey { get { return personality.Key; } }
        public string PersonalityName { get { return personality.Name; } }
        public bool CanPet { get { return personality.Pettable; } }
        public string MoodMode { get { return moodMode; } }
        public double MoodEnergy { get { return moodLevels[0]; } }
        public double MoodCuriosity { get { return moodLevels[1]; } }
        public double MoodExcitement { get { return moodLevels[2]; } }
        public double MoodAffection { get { return moodLevels[3]; } }
        public double MoodSleepiness { get { return moodLevels[4]; } }
        public double DailyTempo { get { return .87 + .22 * moodLevels[0] + .10 * moodLevels[2]; } }
        public int SleepRounds {
            get {
                if (moodLevels[4] > .70 || moodLevels[0] < .30) return 1;
                if (moodLevels[0] > .82 && moodLevels[4] < .20) return 3;
                return 2;
            }
        }

        public static string ValidPersonality(string key)
        {
            if (!string.IsNullOrEmpty(key)) {
                string trimmed = key.Trim();
                for (int i = 0; i < Personalities.Length; i++)
                    if (Personalities[i].Key == trimmed) return trimmed;
            }
            return Personalities[0].Key;
        }

        public static string ValidMood(string value)
        {
            if (string.IsNullOrEmpty(value)) return "auto";
            string trimmed = value.Trim();
            if (trimmed == "auto") return "auto";
            string[] parts = trimmed.Split(',');
            if (parts.Length != 5) return "auto";
            for (int i = 0; i < 5; i++) {
                int n;
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n) ||
                    n < 0 || n > 100 || parts[i] != n.ToString(CultureInfo.InvariantCulture))
                    return "auto";
            }
            return trimmed;
        }

        public static PersonalityProfile FindPersonality(string key)
        {
            string valid = ValidPersonality(key);
            for (int i = 0; i < Personalities.Length; i++)
                if (Personalities[i].Key == valid) return Personalities[i];
            return Personalities[0];
        }

        public int[] CurrentMoodValues()
        {
            var result = new int[5];
            for (int i = 0; i < 5; i++)
                result[i] = (int)Math.Round(Bound(moodLevels[i] * 100.0, 0, 100));
            return result;
        }

        public void ConfigurePersonality(string personalityKey, string mood)
        {
            PersonalityProfile nextProfile = FindPersonality(personalityKey);
            string nextMood = ValidMood(mood);
            bool changed = nextProfile != personality || nextMood != moodMode;
            personality = nextProfile;
            moodMode = nextMood;
            ApplyConfiguredMoodLevels();
            if (changed) {
                signaturePending = true;
                choice = 0;
                lastDaily = null;
                moodSpeed = 0;
                moodTravel = 0;
                if (!personality.Pettable) ClearPetState();
            }
        }

        public void SetPersonality(string personalityKey)
        {
            ConfigurePersonality(personalityKey, moodMode);
        }

        public void SetMood(string mood)
        {
            ConfigurePersonality(personality.Key, mood);
        }

        void ApplyConfiguredMoodLevels()
        {
            if (moodMode == "auto") {
                for (int i = 0; i < 5; i++) moodLevels[i] = personality.Base[i] / 100.0;
            } else {
                string[] parts = moodMode.Split(',');
                for (int i = 0; i < 5; i++)
                    moodLevels[i] = int.Parse(parts[i], CultureInfo.InvariantCulture) / 100.0;
            }
        }

        void ResetMoodMotion()
        {
            ApplyConfiguredMoodLevels();
            moodSpeed = 0;
            moodTravel = 0;
            signaturePending = true;
        }

        void NudgeMoodInteraction(double exciteBoost, double loveBoost)
        {
            if (moodMode != "auto") return;
            moodLevels[2] = Bound(moodLevels[2] + exciteBoost, 0, 1);
            moodLevels[3] = Bound(moodLevels[3] + loveBoost, 0, 1);
            moodLevels[4] = Bound(moodLevels[4] - exciteBoost * .6, 0, 1);
        }

        void UpdateMood(double dt, double moveDist)
        {
            double instSpeed = moveDist / Math.Max(.001, dt);
            moodSpeed += (instSpeed - moodSpeed) * (1 - Math.Exp(-dt / .08));
            moodTravel = Math.Min(1800, moodTravel + moveDist);
            if (moodMode != "auto") return;

            double moving = Bound(moodSpeed / 660.0, 0, 1);
            double rest = activity == Activity.Sleep ? 1.0 : Smooth((quiet - 1.0) / 9.0);
            StepMoodDim(0, -.25 * moodLevels[2] + .18 * rest, dt, 4.0);
            StepMoodDim(1, .18 * moving, dt, 4.0);
            StepMoodDim(2, .45 * moving - .25 * rest, dt, .6);
            StepMoodDim(3, .14 * Smooth((moodTravel - 80.0) / 450.0), dt, 4.0);
            StepMoodDim(4, .31 * rest - .29 * moving, dt, 4.0);
        }

        void StepMoodDim(int index, double delta, double dt, double tau)
        {
            double target = Bound(personality.Base[index] / 100.0 + delta, 0, 1);
            moodLevels[index] += (target - moodLevels[index]) * (1 - Math.Exp(-dt / tau));
        }

        // Choose the next daily action from the remaining unplayed subset in repertoire[choice..],
        // preserving full 13-action cycle coverage while reflecting active personality & mood.
        string ChooseMoodDaily()
        {
            if (choice >= repertoire.Length) choice = 0;

            double energy = moodLevels[0], curiosity = moodLevels[1], excitement = moodLevels[2];
            double love = moodLevels[3], sleepy = moodLevels[4];
            string special = null;
            if (moodMode == "auto") {
                if (signaturePending) special = personality.Favorites[0];
                else if (moodTravel > 700 && energy > .55) special = "hunt";
                else if (sleepy > .72) special = "yawn";
                else if (love > .80 && random.NextDouble() < .5) special = "rub";
            } else {
                if (sleepy > .75 || energy < .17) special = "dream";
                else if (love > .72) special = excitement > .60 ? "knead" : "rub";
                else if (energy > .58 && excitement > .65) special = "pounce";
                else if (curiosity > .68) special = "tilt";
                else if (sleepy > .52 || energy < .38) special = "yawn";
                else special = excitement > .50 ? "hunt" : "loaf";
            }
            signaturePending = false;

            int pick = -1;
            if (special != null) {
                for (int i = choice; i < repertoire.Length; i++) {
                    if (repertoire[i] == special && (choice > 0 || repertoire[i] != lastDaily)) {
                        pick = i;
                        break;
                    }
                }
            }

            if (pick < 0) {
                // Build weighted pool from remaining unplayed actions, boosting the active
                // personality's 3 signature favorites (matching web/life.js choices.concat).
                int total = 0;
                for (int i = choice; i < repertoire.Length; i++) {
                    if (choice == 0 && repertoire[i] == lastDaily && repertoire.Length > 1) continue;
                    total += IsFavorite(repertoire[i]) ? 2 : 1;
                }
                if (total <= 0) {
                    pick = choice;
                } else {
                    int roll = random.Next(total);
                    for (int i = choice; i < repertoire.Length; i++) {
                        if (choice == 0 && repertoire[i] == lastDaily && repertoire.Length > 1) continue;
                        int w = IsFavorite(repertoire[i]) ? 2 : 1;
                        if (roll < w) { pick = i; break; }
                        roll -= w;
                    }
                    if (pick < 0) pick = choice;
                }
            }

            string next = repertoire[pick];
            // Leave longer clips in the shuffle for a break between catches when play is enabled.
            if (AllowPlay && !ToyActive && (next == "rub" || quiet + lengths[clips[next]] / DailyTempo + .1 > PlayDelay))
                return null;
            repertoire[pick] = repertoire[choice];
            repertoire[choice++] = next;
            moodTravel = 0;
            return lastDaily = next;
        }

        bool IsFavorite(string actionName)
        {
            string[] favs = personality.Favorites;
            for (int i = 0; i < favs.Length; i++)
                if (favs[i] == actionName) return true;
            return false;
        }
    }
}
