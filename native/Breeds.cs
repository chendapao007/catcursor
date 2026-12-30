using System;
using SkiaSharp;

namespace CatCursorLite
{
    enum AnimalKind { Cat, Dog, Hamster, Rabbit }

    enum CoatPattern
    {
        Solid,
        Tabby,
        Siamese,
        Ragdoll,
        Calico,
        Tuxedo
    }

    // Visual coat palette, marking pattern, silhouette proportions and default
    // personality link for pets (ported faithfully from web/cat_lib.js + web/breeds.js).
    sealed class BreedSpec
    {
        public readonly string Key;
        public readonly AnimalKind Kind;
        public readonly float BodyLength, LegHeight, Snout, EarLength, TailLength;
        public readonly string Name;
        public readonly string DefaultPersonality;
        public readonly CoatPattern Pattern;
        public readonly SKColor Fur, Rim, Eye, Lid, Mouth, Stripe, Accent;
        public readonly bool HasPupil;
        public readonly SKColor Pupil;
        public readonly bool LightFace; // Determines dizzy spiral contrast color

        // Model-space silhouette proportions (black cat = baseline).
        public readonly float PelvisR, ChestR, NeckR, PawR, TailR0, TailR1;
        public readonly float SkullX, SkullY, SkullZ;

        // Per-breed biomechanical motion personality (applied strictly on presentation pose).
        public readonly float PostureLift;   // Neck/head carriage elegance
        public readonly float GaitBounce;    // Gallop spine arch & vertical stride spring
        public readonly float WalkWaddle;    // Counter-phase lateral stroll sway
        public readonly float BankFactor;    // Centrifugal inward corner banking
        public readonly float SettleWeight;  // Landing & braking elastic cushion depth
        public readonly float BreathScale;   // Asymmetric ribcage breathing amplitude
        public readonly float EarLiveliness; // Ear follow-through bounce & acoustic swivel
        public readonly float TiltScale;     // Curious head-tilt expressiveness
        public readonly float TailWaveAmp;   // Traveling S-wave tail amplitude
        public readonly float TailWaveFreq;  // Traveling S-wave tail propagation speed
        public readonly float TailLift;      // Natural vertical tail carriage bias
        public readonly float TailHook;      // Friendly question-mark tail tip curl
        public readonly float VoicePitch;    // Breed-specific meow vocal pitch multiplier

        public BreedSpec(string key, string name, string defaultPersonality, CoatPattern pattern,
            uint fur, uint rim, uint eye, uint lid, uint mouth, uint? pupil, uint stripe, uint accent,
            bool lightFace,
            float pelvisR = 14.8f, float chestR = 14.6f, float neckR = 10.6f, float pawR = 5.1f,
            float tailR0 = 4.5f, float tailR1 = 1.7f,
            float skullX = 26f, float skullY = 20f, float skullZ = 21.5f,
            float postureLift = 0f, float gaitBounce = 1f, float walkWaddle = .75f,
            float bankFactor = 1f, float settleWeight = 1f, float breathScale = 1f,
            float earLiveliness = 1f, float tiltScale = 1f,
            float tailWaveAmp = 1f, float tailWaveFreq = 1f, float tailLift = 0f, float tailHook = .10f,
            float voicePitch = 1f,
            AnimalKind kind = AnimalKind.Cat, float length = 1, float height = 1,
            float snout = 0, float ear = 0, float tail = 52)
        {
            Key = key; Kind = kind; BodyLength = length; LegHeight = height;
            Snout = snout; EarLength = ear; TailLength = tail;
            Name = name;
            DefaultPersonality = defaultPersonality;
            Pattern = pattern;
            Fur = Color(fur);
            Rim = Color(rim, 235);
            Eye = Color(eye);
            Lid = Color(lid);
            Mouth = Color(mouth);
            HasPupil = pupil.HasValue;
            Pupil = pupil.HasValue ? Color(pupil.Value) : SKColors.Transparent;
            Stripe = Color(stripe);
            Accent = Color(accent);
            LightFace = lightFace;
            PelvisR = pelvisR;
            ChestR = chestR;
            NeckR = neckR;
            PawR = pawR;
            TailR0 = tailR0;
            TailR1 = tailR1;
            SkullX = skullX;
            SkullY = skullY;
            SkullZ = skullZ;
            PostureLift = postureLift;
            GaitBounce = gaitBounce;
            WalkWaddle = walkWaddle;
            BankFactor = bankFactor;
            SettleWeight = settleWeight;
            BreathScale = breathScale;
            EarLiveliness = earLiveliness;
            TiltScale = tiltScale;
            TailWaveAmp = tailWaveAmp;
            TailWaveFreq = tailWaveFreq;
            TailLift = tailLift;
            TailHook = tailHook;
            VoicePitch = voicePitch;
        }

        static SKColor Color(uint rgb, byte alpha = 255)
        {
            return new SKColor((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), alpha);
        }

        public static readonly BreedSpec[] All = {
            // Black: sleek stealth hunter — taut banking, nimble landings, crisp tip-twitching tail
            new BreedSpec("black", "黑猫", "hunter", CoatPattern.Solid,
                fur: 0x050505, rim: 0x414141, eye: 0xEAB73C, lid: 0xEAB73C, mouth: 0xA32A38,
                pupil: null, stripe: 0, accent: 0, lightFace: false,
                postureLift: 0f, gaitBounce: 1.04f, walkWaddle: .65f, bankFactor: 1.15f,
                settleWeight: .92f, breathScale: .95f, earLiveliness: 1.12f, tiltScale: 1.00f,
                tailWaveAmp: 1.05f, tailWaveFreq: 1.06f, tailLift: 0f, tailHook: .08f, voicePitch: 1.00f),

            // Orange: happy chonk — bouncy heavy trotting waddle, deep cozy breath, wide lazy tail sweep
            new BreedSpec("orange", "橘色虎斑猫", "lazy", CoatPattern.Tabby,
                fur: 0xEE8E35, rim: 0xB4520F, eye: 0xFFF3D6, lid: 0x4A1F06, mouth: 0x6B1420,
                pupil: 0x1D0D04, stripe: 0xC55F14, accent: 0xC55F14, lightFace: true,
                postureLift: -.55f, gaitBounce: 1.18f, walkWaddle: 1.45f, bankFactor: .82f,
                settleWeight: 1.28f, breathScale: 1.32f, earLiveliness: .86f, tiltScale: .94f,
                tailWaveAmp: 1.12f, tailWaveFreq: .80f, tailLift: .05f, tailHook: .14f, voicePitch: .93f),

            // British: plump royal gentleman — dignified grounded plush waddle, cushioned landings, thick slow velvet tail
            new BreedSpec("british", "英短蓝猫", "gentle", CoatPattern.Solid,
                fur: 0x78899F, rim: 0x45536D, eye: 0xFFC251, lid: 0x29364E, mouth: 0xAD4050,
                pupil: 0x181521, stripe: 0, accent: 0, lightFace: true,
                pelvisR: 16.8f, chestR: 16.5f, neckR: 11.8f, pawR: 5.6f,
                tailR0: 5.7f, tailR1: 3.2f, skullX: 27f, skullY: 21f, skullZ: 22f,
                postureLift: -.85f, gaitBounce: .86f, walkWaddle: 1.38f, bankFactor: .72f,
                settleWeight: 1.35f, breathScale: 1.22f, earLiveliness: .78f, tiltScale: .88f,
                tailWaveAmp: .76f, tailWaveFreq: .72f, tailLift: -.06f, tailHook: .06f, voicePitch: .89f),

            // Siamese: lithe regal acrobat — elevated proud neck, springy stride, rapid radar ears & sinuous whip tail
            new BreedSpec("siamese", "暹罗猫", "chatty", CoatPattern.Siamese,
                fur: 0xEFD5B0, rim: 0x815E50, eye: 0x79DEFF, lid: 0xFFDDAD, mouth: 0xAD4050,
                pupil: 0x181521, stripe: 0, accent: 0x533B39, lightFace: false,
                pelvisR: 13.4f, chestR: 13.8f, neckR: 9.8f, pawR: 4.9f,
                tailR0: 3.9f, tailR1: 1.5f, skullX: 24f, skullY: 20f, skullZ: 21f,
                postureLift: 1.55f, gaitBounce: 1.24f, walkWaddle: .50f, bankFactor: 1.28f,
                settleWeight: .78f, breathScale: .85f, earLiveliness: 1.38f, tiltScale: 1.22f,
                tailWaveAmp: 1.24f, tailWaveFreq: 1.28f, tailLift: .14f, tailHook: .18f, voicePitch: 1.13f),

            // Ragdoll: silky floating cloud — cushioned glide, affectionate head tilt, proud fluffy plume tail
            new BreedSpec("ragdoll", "布偶猫", "clingy", CoatPattern.Ragdoll,
                fur: 0xF7EFE5, rim: 0x9E8B7D, eye: 0x93E7FF, lid: 0x382F32, mouth: 0xAD4050,
                pupil: 0x181521, stripe: 0, accent: 0x847772, lightFace: true,
                pelvisR: 15.6f, chestR: 16.8f, neckR: 13.8f, pawR: 5.3f,
                tailR0: 7.4f, tailR1: 4.4f, skullX: 26.5f, skullY: 20.5f, skullZ: 21.8f,
                postureLift: .55f, gaitBounce: .90f, walkWaddle: 1.05f, bankFactor: .84f,
                settleWeight: 1.15f, breathScale: 1.18f, earLiveliness: .92f, tiltScale: 1.28f,
                tailWaveAmp: .92f, tailWaveFreq: .76f, tailLift: .28f, tailHook: .26f, voicePitch: 1.05f),

            // Silver: athletic parkour hunter — crisp prance, bold corner banking, alert radar ears, snappy tail
            new BreedSpec("silver", "美短银虎斑", "hyper", CoatPattern.Tabby,
                fur: 0xC6CDD3, rim: 0x536070, eye: 0x99CC66, lid: 0x2C3A35, mouth: 0xAD4050,
                pupil: 0x181521, stripe: 0x515865, accent: 0x515865, lightFace: true,
                tailR0: 5.0f, tailR1: 2.3f,
                postureLift: .35f, gaitBounce: 1.22f, walkWaddle: .72f, bankFactor: 1.32f,
                settleWeight: .84f, breathScale: .92f, earLiveliness: 1.26f, tiltScale: 1.10f,
                tailWaveAmp: 1.16f, tailWaveFreq: 1.22f, tailLift: .12f, tailHook: .15f, voicePitch: 1.04f),

            // Calico: sassy curious explorer — jaunty step, expressive head tilts, high cheerful question-mark tail
            new BreedSpec("calico", "三花猫", "curious", CoatPattern.Calico,
                fur: 0xFFF7E9, rim: 0x957262, eye: 0x93C974, lid: 0x663D2C, mouth: 0xAD4050,
                pupil: 0x181521, stripe: 0xE98A38, accent: 0x242231, lightFace: true,
                postureLift: .45f, gaitBounce: 1.15f, walkWaddle: 1.00f, bankFactor: 1.12f,
                settleWeight: .95f, breathScale: 1.00f, earLiveliness: 1.28f, tiltScale: 1.32f,
                tailWaveAmp: 1.18f, tailWaveFreq: 1.14f, tailLift: .22f, tailHook: .34f, voicePitch: 1.07f),

            // Tuxedo: dramatic energetic goofball — springy bounce, playful corner lean, animated sweeping tail
            new BreedSpec("tuxedo", "奶牛猫", "mischief", CoatPattern.Tuxedo,
                fur: 0x242231, rim: 0x625E72, eye: 0xFFD667, lid: 0xFFDC86, mouth: 0xAD4050,
                pupil: 0x181521, stripe: 0xFFF7E9, accent: 0x242231, lightFace: false,
                postureLift: .35f, gaitBounce: 1.26f, walkWaddle: 1.12f, bankFactor: 1.26f,
                settleWeight: 1.04f, breathScale: 1.05f, earLiveliness: 1.22f, tiltScale: 1.18f,
                tailWaveAmp: 1.26f, tailWaveFreq: 1.28f, tailLift: .18f, tailHook: .28f, voicePitch: 1.01f),

            new BreedSpec("dog","棕色狗","mischief",CoatPattern.Solid,
                0xB67345,0x693C29,0xFFEDCF,0x412920,0xC55A64,0x291D19,0xFFE1AB,0x673826,true,
                kind:AnimalKind.Dog, length:1.08f, height:1.08f, snout:11, ear:20, tail:34, tailR1:3),
            new BreedSpec("pug","巴哥犬","lazy",CoatPattern.Solid,
                0xE4C69D,0x795543,0xFFFAEB,0x403236,0xCF6879,0x251F21,0x58413B,0x49332E,true,
                pelvisR:16, chestR:17, skullX:28, kind:AnimalKind.Dog, length:.85f, height:.8f,
                snout:4, ear:13, tail:32, tailR1:3.4f),
            new BreedSpec("dachshund","腊肠犬","curious",CoatPattern.Solid,
                0x693B2C,0x372021,0xFFE7BE,0x31191A,0xD96877,0x241919,0xE79954,0x402122,false,
                pelvisR:12, chestR:13, skullX:22, skullY:18, kind:AnimalKind.Dog, length:1.48f,
                height:.62f, snout:15, ear:25, tail:32, tailR0:3.4f),
            new BreedSpec("golden","金毛寻回犬","clingy",CoatPattern.Solid,
                0xE9AD52,0xA46228,0xFFF6DE,0x573426,0xD45C73,0x30201D,0xFFE0A1,0xBF702C,true,
                pelvisR:16, chestR:18, neckR:14, tailR0:7, tailR1:5, skullX:27,
                kind:AnimalKind.Dog, length:1.15f, height:1.12f, snout:10, ear:24, tail:39),
            new BreedSpec("hamster","金丝熊","gentle",CoatPattern.Solid,
                0xF4BC72,0xAF6A36,0xFFF8E7,0x573426,0xCF6674,0x2F201E,0xFFF3D9,0xE58E79,true,
                pelvisR:16, chestR:14, pawR:4.2f, skullX:23, skullY:19, skullZ:18,
                kind:AnimalKind.Hamster, length:.55f, height:.68f, ear:7, tail:0),
            new BreedSpec("rabbit","灰兔","hyper",CoatPattern.Solid,
                0xACB6C6,0x626E83,0xFFFAEF,0x343344,0xD57681,0x272534,0xF2F4FA,0xE398A6,true,
                pelvisR:18, chestR:14, skullX:23, skullY:21, skullZ:19,
                kind:AnimalKind.Rabbit, length:.82f, height:.86f, ear:32, tail:8)
        };

        public static string ValidKey(string key)
        {
            if (!string.IsNullOrEmpty(key)) {
                string trimmed = key.Trim();
                for (int i = 0; i < All.Length; i++)
                    if (All[i].Key == trimmed) return trimmed;
            }
            return All[0].Key;
        }

        public static BreedSpec Find(string key)
        {
            string valid = ValidKey(key);
            for (int i = 0; i < All.Length; i++)
                if (All[i].Key == valid) return All[i];
            return All[0];
        }
    }
}
