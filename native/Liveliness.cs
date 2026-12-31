using System;
using System.Drawing;

namespace CatCursorLite
{
    // Expressive secondary motion (natural/slow blink, curious head tilt, radar ears,
    // living breath, tail inertia & mood sway, micro-FX) plus full 8-direction desktop
    // icon carry/push/lift/fast-cling/recycle-warn/tumble/drop choreography.
    // Visual overlays stay strictly on the presentation copy in FacePose so bone lengths
    // and existing interaction invariants remain untouched.
    sealed partial class Motion
    {
        bool liveEye;
        double liveOpen = 1;
        double blinkTimer = 2.6, blinkAge = -1, blinkDuration = .15;
        bool blinkSlow, blinkDoubleQueued;
        double calmWatchTime, slowBlinkSmile, eyeWiden;

        double neckRoll, tiltSign = 1, curiousAfterStop;
        double earTwitchTimer = 2.8, earTwitchAge = -1;
        int earTwitchSide;
        double earBack, earPerk;
        double breathLevel;

        double tailLag, tailMoodPhase, tailMoodAmp;

        double alertAge = -1, alertFx;
        double happyAge = -1, happyFx;
        double sweatFx;
        double brakeFx, brakeDirX = 1, brakeDirY;
        double iconCelebrate, iconBubbleAge = -1, iconBubble;
        double playBubbleAge = -1, playBubble, playBubbleCooldown;

        // Interactive petting / scratching state (head-rub & rump "elevator butt") + micro-vocalizations + head shake
        bool petActive, petUpdatedThisFrame, petSuppressedThisFrame;
        double petPath, petStrokeX, petStrokeY, petLastDirX, petLastDirY;
        int petReversals, petRubDir = 1;
        double petOnTime, petNearOffTime, petOffGrace, petIdleTime, petTotalTime;
        double petLevel, petRumpMix, petSwayPhase, petBubbleCooldown;
        double petDeepPhase, petStage1, petStage2, petStage3;
        double petLingerTime, petSavedTime, petStretchAge = -1, petStretch, petAfterglowAge = -1, petAfterglow;
        int petMeltSide = 1, petBegPaw;
        bool petStage2Trilled;
        double purrLevel;
        double trillCooldown, chatterCooldown, chatterAge = -1;
        double headShakeAge = -1;
        const double HeadShakeDuration = .36;

        // Desktop icon carry state
        bool iconHold, iconDrag;
        IconHitInfo iconInfo;
        Point iconStart, iconLast, iconStrokeOrigin;
        double iconDist, iconSpeed, iconPauseTime;
        double lastIconVelX = 1, lastIconVelY;
        int carrySector, carryTurnLeg = 8;
        double carryEntry, carryBeat, carryEffort, carryFast, carryTurnLeft;
        double carryYaw, carryTurnFrom, carryEntryYaw;
        double carryAnchorX, carryAnchorY, carryPrevOffX, carryPrevOffY;
        double recycleWarn, recycleBubbleCooldown;
        bool wasNearRecycle;
        readonly Joint[] carryRaw = new Joint[EarStart + 2];
        readonly Joint[] carryPrev = new Joint[EarStart + 2];
        readonly Joint[] carryBlended = new Joint[EarStart + 2];
        readonly Joint[] carryEntryPose = new Joint[EarStart + 2];
        readonly Joint[] carryTailFrom = new Joint[EarStart + 2];
        readonly Joint[] carryTailTo = new Joint[EarStart + 2];
        float carryPrevOpen = 1, carryEntryOpen = 1;
        Joint carryPrevExpr, carryEntryExpr;
        double carryEntryOffX, carryEntryOffY;

        // Desktop icon pack -> carry -> unpack parcel choreography
        double packAge = -1, unpackAge = -1;
        public int ParcelStage { get; private set; } // 0=None, 1=Packing, 2=Carrying, 3=Unpacking
        public float ParcelProgress { get; private set; }
        public double ParcelX { get; private set; }
        public double ParcelY { get; private set; }
        public float ParcelHalfW { get; private set; }
        public float ParcelHalfH { get; private set; }
        public float ParcelTilt { get; private set; }
        public float ParcelBob { get; private set; }
        public float ParcelSpeed { get; private set; }
        public float ParcelVelX { get; private set; }
        public float ParcelVelY { get; private set; }
        public bool ParcelFlingUnpack { get; private set; }
        public float ParcelFx { get { return ParcelStage != 0 ? 1f : 0f; } }
        public float ParcelWarn { get { return (float)recycleWarn; } }
        public bool ParcelInFront { get { return iconDrag && (carrySector == 1 || carrySector == 2 || carrySector == 3); } }

        // Sudden-release inertia tumble state
        double iconTumble, iconTumbleTotal;
        double tumbleYaw, tumbleDirX = 1, tumbleDirY, tumbleSlide;

        static readonly string[] iconDropWords = { "YAY!", "PURR~", "NYA!", "HI!" };
        static readonly string[] yarnPlayWords = { "PLAY?", "NYA!", "YAY!", "MEEP!" };
        static readonly string[] recycleWarnWords = { "HEY!", "MRRP?" };
        static readonly string[] petWords = { "PURR~", "MIAO~", "NYA!" };
        static readonly string[] petBegWords = { "PURR~", "MIAO~", "NYA!" };

        public bool IconHolding { get { return iconHold; } }
        public bool IconDragging { get { return iconDrag; } }
        public bool IconTumbling { get { return iconTumble > 0; } }
        public bool RecycleWarning { get { return recycleWarn > .25; } }
        public int CarrySector { get { return carrySector; } }
        public bool Petting { get { return petActive || petLevel > .15; } }
        public float PetLevel { get { return (float)petLevel; } }
        public float PetRumpMix { get { return (float)petRumpMix; } }
        public float PetStage1 { get { return (float)petStage1; } }
        public float PetStage2 { get { return (float)petStage2; } }
        public float PetStage3 { get { return (float)petStage3; } }
        public float PetAfterglow { get { return (float)petAfterglow; } }
        public int PetStage { get { return petStage3 > .35 ? 3 : petStage2 > .35 ? 2 : petStage1 > .35 ? 1 : 0; } }
        public float PurrIntensity
        {
            get
            {
                double typingPurr = (typingCompanionDuration > 2.2 && typingEnergy > .10)
                    ? .18 * typingEnergy * Math.Max(controlBlend, typingAvoiding ? 1.0 : 0.0)
                    : 0.0;
                return (float)Math.Max(Math.Max(purrLevel, winNapWeight * .30), typingPurr);
            }
        }
        public bool HeadShaking { get { return headShakeAge >= 0; } }
        public float AlertFx { get { return (float)alertFx; } }
        public float HappyFx { get { return (float)Math.Max(happyFx, Math.Max(petLevel * (.72 + .28 * petStage1), petAfterglow * .45)); } }
        public float SweatFx { get { return (float)sweatFx; } }
        public float BrakeFx { get { return (float)brakeFx; } }
        public float ExtraBubble { get { return (float)Math.Max(iconBubble, playBubble); } }
        public float LiveOpen { get { return liveEye ? (float)liveOpen : Open; } }
        internal double NeckRoll { get { return neckRoll; } }
        internal double BrakeDirX { get { return brakeDirX; } }
        internal double BrakeDirY { get { return brakeDirY; } }

        void ClearLiveliness()
        {
            liveEye = false;
            liveOpen = 1;
            blinkTimer = 2.6; blinkAge = -1; blinkDuration = .15;
            blinkSlow = blinkDoubleQueued = false;
            calmWatchTime = slowBlinkSmile = eyeWiden = 0;
            neckRoll = curiousAfterStop = 0;
            tiltSign = 1;
            earTwitchTimer = 2.8; earTwitchAge = -1; earTwitchSide = 0;
            earBack = earPerk = breathLevel = 0;
            tailLag = tailMoodPhase = tailMoodAmp = 0;
            alertAge = -1; alertFx = 0;
            happyAge = -1; happyFx = 0;
            sweatFx = 0;
            brakeFx = 0; brakeDirX = 1; brakeDirY = 0;
            iconCelebrate = 0;
            iconBubbleAge = -1; iconBubble = 0;
            playBubbleAge = -1; playBubble = 0; playBubbleCooldown = 0;
            ClearAllPetEffects();
            petLevel = petRumpMix = petSwayPhase = petBubbleCooldown = 0;
            purrLevel = 0;
            trillCooldown = chatterCooldown = 0;
            chatterAge = -1;
            headShakeAge = -1;
            iconHold = iconDrag = false;
            iconInfo = new IconHitInfo();
            iconDist = iconSpeed = iconPauseTime = 0;
            lastIconVelX = 1; lastIconVelY = 0;
            carrySector = 0; carryTurnLeg = 8;
            carryEntry = carryBeat = carryEffort = carryFast = carryTurnLeft = 0;
            recycleWarn = recycleBubbleCooldown = 0;
            wasNearRecycle = false;
            iconTumble = iconTumbleTotal = 0;
            packAge = unpackAge = -1;
            ParcelStage = 0;
            ParcelProgress = 0;
            ParcelTilt = ParcelBob = ParcelSpeed = 0;
            ParcelVelX = 1; ParcelVelY = 0;
            ParcelFlingUnpack = false;
            ClearBiomechanics();
            ClearControlInteract();
            ClearWindowPerch();
            ClearMusicRhythm();
        }

        void TriggerAlert()
        {
            alertAge = 0;
            alertFx = 1;
        }

        void TriggerPlayBubble()
        {
            if (playBubbleCooldown > 0 || Meow > 0 || LifeFx.Z > 0 || iconBubble > 0) return;
            IdleWord(yarnPlayWords);
            playBubbleAge = 0;
            playBubbleCooldown = 6.5;
        }

        void TriggerRecycleBubble()
        {
            if (recycleBubbleCooldown > 0 || Meow > 0 || LifeFx.Z > 0) return;
            IdleWord(recycleWarnWords);
            playBubbleAge = 0;
            recycleBubbleCooldown = 2.6;
        }

        void TriggerTrill()
        {
            if (trillCooldown > 0) return;
            SoundTrillEvents++;
            trillCooldown = 2.4;
        }

        void TriggerChatter()
        {
            if (chatterCooldown > 0 || chatterAge >= 0) return;
            SoundChatterEvents++;
            chatterAge = 0;
            chatterCooldown = 7.5;
        }

        internal void TriggerHeadShake()
        {
            if (Stunned || Pulling || iconDrag || iconTumble > 0 || rolling > 0) return;
            headShakeAge = 0;
        }

        void ClearPetState()
        {
            petActive = petUpdatedThisFrame = petSuppressedThisFrame = false;
            petPath = petStrokeX = petStrokeY = petLastDirX = petLastDirY = 0;
            petReversals = 0; petRubDir = 1;
            petOnTime = petNearOffTime = petOffGrace = petIdleTime = petTotalTime = 0;
            petStage2Trilled = false;
        }

        void ClearAllPetEffects()
        {
            ClearPetState();
            petDeepPhase = petStage1 = petStage2 = petStage3 = 0;
            petLingerTime = petSavedTime = 0;
            petStretchAge = -1; petStretch = 0;
            petAfterglowAge = -1; petAfterglow = 0;
            petMeltSide = 1; petBegPaw = 0;
        }

        void StartPetAfterglow(Point p)
        {
            petAfterglowAge = 0;
            petBegPaw = p.X >= X ? 0 : 1;
            if (petBubbleCooldown <= 0 && Meow <= 0 && LifeFx.Z <= 0 && iconBubble <= 0 && playBubble <= 0) {
                IdleWord(petBegWords);
                playBubbleAge = 0;
                petBubbleCooldown = 3.2;
            }
        }

        // Petting is strictly governed by personality temperament (CanPet):
        // - Pettable personalities (clingy, lazy, gentle, chatty) NEVER dodge the cursor; any gentle
        //   stroke, back-and-forth rub, or head circle effortlessly melts into purring bliss.
        // - Aloof personalities (hunter, hyper, mischief, curious) are strictly non-pettable and keep
        //   crisp, uncompromising dodge & jump-dodge reactions.
        bool UpdatePetProbe(Point p, double now, double dt, double scale, bool onCat, double dx, double dy)
        {
            bool blocked = !CanPet || InputHeld || Stunned || Pulling || edge != 0 || iconHold || iconDrag ||
                iconTumble > 0 || rolling > 0 || dodging > 0 || striking || taps.Count > 0;
            if (blocked) {
                ClearAllPetEffects();
                return false;
            }

            double step = Length(dx, dy);
            double spd = step / Math.Max(.001, dt);
            double bodyDist = Length((p.X - X) / scale, (p.Y - Y) / scale + 26);
            bool nearBody = onCat || bodyDist <= 72;

            if (petActive) {
                bool fleeFast = spd > 1400 && !onCat;
                bool timedOut = petOffGrace > .26 || petNearOffTime > .45 || petIdleTime > .70;
                if (fleeFast || timedOut) {
                    bool cleanStop = !(spd > 950 && !onCat);
                    petSavedTime = petTotalTime;
                    double s1Now = petStage1, s2Now = petStage2, s3Now = petStage3;
                    ClearPetState();
                    if (cleanStop && (s2Now > .35 || s3Now > .20)) {
                        petLingerTime = s3Now > .25 ? 1.35 : .65;
                    } else if (cleanStop && s1Now > .40) {
                        StartPetAfterglow(p);
                    }
                    return petLingerTime > 0 || petAfterglowAge >= 0;
                }
                petLingerTime = 0;
                petAfterglowAge = -1; petAfterglow = 0;
                petStretchAge = -1; petStretch = 0;

                petOffGrace = nearBody ? 0 : petOffGrace + dt;
                petNearOffTime = onCat ? 0 : petNearOffTime + dt;
                petIdleTime = step >= .25 ? 0 : petIdleTime + dt;

                petTotalTime += dt;
                petSwayPhase += dt * (4.6 + Math.Min(3.4, spd / 90.0));
                if (petSwayPhase > Math.PI * 200) petSwayPhase -= Math.PI * 200;

                // Latch side-flop direction once before melting into Stage 2 so belly rolls toward viewer in profile.
                if (petTotalTime >= 5.0 && petStage2 < .02) {
                    petMeltSide = Math.Abs(Math.Sin(yaw)) >= .25
                        ? (Math.Sin(yaw) > 0 ? -1 : 1)
                        : (petRubDir != 0 ? petRubDir : 1);
                }
                if (petTotalTime >= 5.2 && !petStage2Trilled) {
                    petStage2Trilled = true;
                    TriggerTrill();
                }

                // Head/chin rub vs Back/rump ("elevator butt") zone detection.
                // When facing straight toward the viewer, the head sits in front of the pelvis so
                // front silhouette rubbing is naturally a head/chin rub.
                double hx = X + J[4].X * scale, hy = Y + Project(J[4]) * scale;
                double rx = X + J[0].X * scale, ry = Y + Project(J[0]) * scale;
                double headRumpDist = Length(rx - hx, ry - hy);
                bool rumpAccessible = headRumpDist >= 16 * scale || J[7].Z < .20f;
                bool onRump = rumpAccessible && (Length(p.X - rx, p.Y - ry) + 4 * scale < Length(p.X - hx, p.Y - hy));
                petRumpMix += ((onRump ? 1.0 : 0.0) - petRumpMix) * (1 - Math.Exp(-dt / .14));

                // Petting genuinely builds affection & gently calms excitement!
                NudgeMoodInteraction(.012 * dt, .22 * dt);

                if (petTotalTime > 1.2 && petStage3 <= .45 && petBubbleCooldown <= 0 &&
                    Meow <= 0 && LifeFx.Z <= 0 && iconBubble <= 0 && playBubble <= 0) {
                    IdleWord(petWords);
                    playBubbleAge = 0;
                    petBubbleCooldown = PersonalityKey == "chatty" ? 3.4 : 4.8;
                }
                return true;
            }

            // Cozy post-pet linger (Stage 2/3): stay melted/dozing briefly before lazy stretch + afterglow.
            if (petLingerTime > 0) {
                if (bodyDist > 260 || (spd > 750 && !onCat)) {
                    petLingerTime = 0;
                    petStretchAge = 0;
                    return false;
                }
                if (onCat && step >= .25 && spd <= 650) {
                    petActive = true;
                    petTotalTime = Math.Max(2.2, petSavedTime * .75);
                    petLingerTime = 0;
                    petOffGrace = petNearOffTime = petIdleTime = 0;
                    petStage2Trilled = petTotalTime >= 5.2;
                    ClearArc();
                    TriggerTrill();
                    return true;
                }
                petLingerTime = Math.Max(0, petLingerTime - dt);
                if (petLingerTime <= 0) {
                    petStretchAge = 0;
                    if (bodyDist <= 260) StartPetAfterglow(p);
                }
                return true;
            }

            // Stop-petting afterglow ("讨摸"): gentle paw wave + seamless resume if hand returns.
            if (petAfterglowAge >= 0) {
                if (bodyDist > 280 || (spd > 800 && !onCat)) {
                    petAfterglowAge = -1; petAfterglow = 0;
                    return false;
                }
                if (onCat && step >= .25 && spd <= 650) {
                    petActive = true;
                    petTotalTime = Math.Max(2.2, petSavedTime * .75);
                    petAfterglowAge = -1; petAfterglow = 0;
                    petOffGrace = petNearOffTime = petIdleTime = 0;
                    petStage2Trilled = petTotalTime >= 5.2;
                    ClearArc();
                    TriggerTrill();
                    return true;
                }
                return bodyDist <= 260;
            }

            // Not yet in full petting bliss: for a CanPet cat, hold peacefully in place whenever
            // the cursor is resting or stroking on the body, and trigger full petting on either:
            // (a) any tiny back-and-forth / circular rub, or (b) a smooth gentle stroke (>= 0.14s).
            // Fast fly-by sweeps across the screen (> 550 px/s, < 0.10s on body) pass through cleanly.
            bool onOrOvershoot = onCat || (petPath >= 2.0 && nearBody && petNearOffTime < .24);
            if (!onOrOvershoot) {
                ClearPetState();
                return false;
            }

            petNearOffTime = onCat ? 0 : petNearOffTime + dt;
            if (step >= .25 && spd <= 1250) {
                petIdleTime = 0;
                if (onCat && spd <= 520) petOnTime += dt;
                petPath += Math.Min(step, 12.0);
                petStrokeX += dx;
                petStrokeY += dy;
                double sLen = Length(petStrokeX, petStrokeY);
                if (sLen >= 3.2) {
                    double ux = petStrokeX / sLen, uy = petStrokeY / sLen;
                    if (Length(petLastDirX, petLastDirY) < .5) {
                        petLastDirX = ux; petLastDirY = uy;
                    } else if (ux * petLastDirX + uy * petLastDirY < -.15) {
                        petReversals++;
                        petRubDir = ux >= 0 ? 1 : -1;
                        petLastDirX = ux; petLastDirY = uy;
                    }
                    petStrokeX = petStrokeY = 0;
                }
                bool rubbed = petReversals >= 1 && petPath >= 6.0;
                bool gentleStroked = onCat && petOnTime >= .14 && petPath >= 8.0 && spd <= 520;
                if (rubbed || gentleStroked) {
                    petActive = true;
                    petTotalTime = 0;
                    petOffGrace = petNearOffTime = petIdleTime = 0;
                    ClearArc();
                    TriggerTrill();
                    return true;
                }
            } else if (step < .25) {
                petIdleTime += dt;
                if (petIdleTime > .35) {
                    petPath = petStrokeX = petStrokeY = petLastDirX = petLastDirY = 0;
                    petReversals = 0;
                    petOnTime = 0;
                }
            }
            // Hold peacefully in place while the pointer sits or gently strokes on a pettable cat.
            return onCat || (petPath >= 2.0 && nearBody);
        }

        void BeginIconHold(Point at, IconHitInfo info)
        {
            // Do not cancel an in-flight paw tap until the drag threshold is actually crossed,
            // so rapid double-clicks on desktop shortcuts animate both taps smoothly.
            iconHold = true;
            iconDrag = false;
            iconInfo = info;
            iconStart = iconLast = iconStrokeOrigin = dragOrigin = at;
            iconDist = iconSpeed = iconPauseTime = 0;
            recycleWarn = 0;
            wasNearRecycle = false;
        }

        // Recover an icon drag if the initial WM_INPUT press missed Explorer's activation window
        // or hit an infotip tooltip, once actual drag motion begins while left button is still held.
        public void StartLateIconDrag(Point downAt, IconHitInfo info)
        {
            if (Stunned || Pulling || edge != 0 || iconHold || iconDrag || !info.Hit) return;
            InterruptLife();
            ClearMomentum();
            dodging = contact = iconTumble = rolling = 0;
            Lift = 0;
            taps.Clear();
            striking = false;
            BeginIconHold(downAt, info);
        }

        bool ReleaseIconHold(Point at, double now)
        {
            if (!iconHold) return false;
            bool wasDrag = iconDrag;
            double moved = iconDist;
            double relSpeed = iconSpeed;
            bool warn = recycleWarn > .25;
            iconHold = iconDrag = false;
            iconPauseTime = 0;
            recycleWarn = 0;
            wasNearRecycle = false;
            if (!wasDrag && Length(iconStart.X - at.X, iconStart.Y - at.Y) < 8 * lastScale) {
                // Short click / double-click on a desktop shortcut: preserve normal tap + bubble behavior.
                Press("L", at, now, 0, false);
                return true;
            }
            if (wasDrag) {
                rejoining = false;
                cooldown = Math.Max(cooldown, .35);
                // Anchor parcel at the exact desktop drop spot and begin unpacking!
                ParcelX = at.X - iconInfo.GrabOffset.X;
                ParcelY = at.Y - iconInfo.GrabOffset.Y;
                ParcelStage = 3;
                unpackAge = 0;
                ParcelProgress = 0;
                packAge = -1;
                ParcelFlingUnpack = relSpeed > 520 && !warn;
                SoundUnpackEvents++;
                if (ParcelFlingUnpack) {
                    // Sudden high-speed fling release: inertia forward tumble roll + bouncy unpack!
                    // StepIconTumble blends Apply(Roll) smoothly from 0->1->0, so clear returning/tailReturn.
                    returning = tailReturn = 0;
                    iconTumbleTotal = .36;
                    iconTumble = iconTumbleTotal;
                    tumbleDirX = lastIconVelX;
                    tumbleDirY = lastIconVelY;
                    tumbleYaw = Math.Atan2(tumbleDirX, tumbleDirY / CameraSin);
                    tumbleSlide = Bound(relSpeed * .11, 52, 96);
                    brakeFx = .92;
                    brakeDirX = tumbleDirX;
                    brakeDirY = tumbleDirY;
                    SoundTugEndEvents++;
                    return true;
                }
                ReleasePose();
                tailReturn = .26;
                if (moved >= 20 && taps.Count < 12) {
                    // Finishing paw pat on the icon's new spot to unwrap the parcel.
                    taps.Enqueue(new Tap { At = at, Paw = random.Next(2), When = now });
                }
                if (moved >= 40) {
                    happyAge = 0;
                    iconCelebrate = 1.0;
                    IdleWord(iconDropWords);
                    iconBubbleAge = 0;
                    NudgeMoodInteraction(.08, .10);
                } else {
                    iconCelebrate = .55;
                }
            }
            return true;
        }

        static double CarryYaw(int sector)
        {
            if (sector == 0) return 1.52;
            if (sector == 4) return -1.52;
            if (sector == 2 || sector == 6) return 0;
            return (sector == 1 || sector == 7) ? 1.16 : -1.16;
        }

        void SampleCarry(int sector, double effort, double fastMix, double u, Joint[] dest,
            out Joint anchor, out float open, out Joint expr)
        {
            if(breed.Kind!=AnimalKind.Cat) {
                anchor=AnimalHold(sector,effort,u,dest,true,fastMix);
                open=1;
                expr=new Joint(0,(float)effort*.22f,0);
                return;
            }
            int id0 = clips["carry_" + sector + "_0"];
            int id1 = clips["carry_" + sector + "_1"];
            int fastDir = (sector == 0 || sector == 1 || sector == 7) ? 1 : -1;
            int idF = clips["carryFast_" + fastDir];
            float ew = (float)Bound(effort, 0, 1);
            float fw = (float)Bound(fastMix, 0, 1);
            double uf = (u * 1.9) % 1;
            for (int k = 0; k < dest.Length; k++) {
                Joint v = Joint.Mix(Channel(id0, k, u), Channel(id1, k, u), ew);
                if (fw > .001f) v = Joint.Mix(v, Channel(idF, k, uf), fw);
                dest[k] = v;
            }
            Joint toeL = Joint.Mix(Channel(id0, 43, u), Channel(id1, 43, u), ew);
            Joint toeR = Joint.Mix(Channel(id0, 44, u), Channel(id1, 44, u), ew);
            if (fw > .001f) {
                toeL = Joint.Mix(toeL, Channel(idF, 43, uf), fw);
                toeR = Joint.Mix(toeR, Channel(idF, 44, uf), fw);
            }
            anchor = (toeL + toeR) * .5f;
            Joint f0 = Channel(id0, 45, u), f1 = Channel(id1, 45, u);
            open = f0.X + (f1.X - f0.X) * ew;
            Joint e0 = Channel(id0, 46, u), e1 = Channel(id1, 46, u);
            expr = Joint.Mix(e0, e1, ew);
            if (fw > .001f) {
                Joint fF = Channel(idF, 45, uf);
                Joint eF = Channel(idF, 46, uf);
                open += (fF.X - open) * fw;
                expr = Joint.Mix(expr, eF, fw);
            }
        }

        static void CarryEdgePoint(int sector, double fastMix, double cx, double cy, double hw, double hh,
            double scale, out double ax, out double ay)
        {
            double sx, sy;
            if (sector == 0 || sector == 4) {
                int dir = sector == 0 ? 1 : -1;
                sx = cx - dir * (hw + 4 * scale);
                sy = cy + hh * .22;
            } else if (sector == 6) {
                sx = cx;
                sy = cy + hh + 5 * scale;
            } else if (sector == 2) {
                sx = cx;
                sy = cy - hh - 11 * scale;
            } else {
                int dir = (sector == 1 || sector == 7) ? 1 : -1;
                bool up = sector == 5 || sector == 7;
                sx = cx - dir * (hw + 2 * scale);
                sy = cy + (up ? hh * .55 : -hh * .35);
            }
            if (fastMix > .001) {
                int fdir = (sector == 0 || sector == 1 || sector == 7) ? 1 : -1;
                double fx = cx - fdir * (hw + 6 * scale);
                double fy = cy + 4 * scale;
                sx += (fx - sx) * fastMix;
                sy += (fy - sy) * fastMix;
            }
            ax = sx;
            ay = sy;
        }

        void ComputeParcelBounds(double scale, out double boxW, out double boxH)
        {
            Rectangle src = iconInfo.TileRect.Width > 8 ? iconInfo.TileRect : iconInfo.IconRect;
            double rawW = src.Width > 8 ? src.Width * .5 : 30 * scale;
            double rawH = src.Height > 8 ? src.Height * .5 : 30 * scale;
            double speedMix = Smooth((iconSpeed - 160) / 680);
            double padX = (7 + 2 * speedMix + Math.Abs(lastIconVelX) * 6 * speedMix) * scale;
            double padY = (6 + 2 * speedMix + Math.Abs(lastIconVelY) * 5 * speedMix) * scale;
            boxW = Bound((rawW + padX) / scale, 28, 41);
            boxH = Bound((rawH + padY) / scale, 26, 40);
        }

        void StepIconHold(Point p, double dt, double scale, Rectangle bounds)
        {
            if (!iconDrag) {
                double span = Length(p.X - iconStart.X, p.Y - iconStart.Y);
                if (span >= 8 * scale) {
                    ClearMomentum();
                    ClearExcitement();
                    taps.Clear();
                    striking = false;
                    rolling = 0;
                    iconDrag = true;
                    iconLast = iconStrokeOrigin = p;
                    iconDist = span / scale;
                    TriggerAlert();
                    SoundPackEvents++;
                    ParcelStage = 1;
                    packAge = 0;
                    unpackAge = -1;
                    ParcelProgress = 0;
                    ParcelFlingUnpack = false;
                    ParcelX = p.X - iconInfo.GrabOffset.X;
                    ParcelY = p.Y - iconInfo.GrabOffset.Y;
                    double initW, initH;
                    ComputeParcelBounds(scale, out initW, out initH);
                    ParcelHalfW = (float)initW;
                    ParcelHalfH = (float)initH;
                    ParcelTilt = ParcelBob = ParcelSpeed = 0;
                    double vx = p.X - iconStart.X, vy = p.Y - iconStart.Y;
                    double vl = Length(vx, vy);
                    if (vl > 1) { lastIconVelX = vx / vl; lastIconVelY = vy / vl; }
                    ParcelVelX = (float)lastIconVelX;
                    ParcelVelY = (float)lastIconVelY;
                    carrySector = (int)Math.Round(Math.Atan2(lastIconVelY, lastIconVelX) * 4 / Math.PI) & 7;
                    carryYaw = carryTurnFrom = CarryYaw(carrySector);
                    carryEntryYaw = yaw;
                    carryEntry = 0;
                    carryBeat = 0;
                    carryEffort = .35;
                    carryFast = 0;
                    carryTurnLeft = 0;
                    Array.Copy(J, carryEntryPose, J.Length);
                    Array.Copy(J, carryRaw, J.Length);
                    Array.Copy(J, carryBlended, J.Length);
                    carryEntryOpen = Open;
                    carryEntryExpr = Expression;
                    // Store initial cat offset relative to the icon center (clamped within 75*scale)
                    // so even a 1500+ px/s yank on frame 1 keeps the parcel glued inside the sprite tile.
                    double dx0 = X - ParcelX, dy0 = Y - ParcelY, d0 = Length(dx0, dy0);
                    double maxEntry = 75 * scale;
                    if (d0 > maxEntry) {
                        dx0 *= maxEntry / d0;
                        dy0 *= maxEntry / d0;
                    }
                    carryEntryOffX = dx0;
                    carryEntryOffY = dy0;
                    carryAnchorX = Bound(ParcelX + dx0, bounds.Left + 40 * scale, bounds.Right - 40 * scale);
                    carryAnchorY = Bound(ParcelY + dy0, bounds.Top + 92 * scale, bounds.Bottom - 22 * scale);
                } else {
                    clock += dt;
                    AnimateStride(0, 0, dt);
                    return;
                }
            }

            clock += dt;
            double mdx = (p.X - iconLast.X) / scale, mdy = (p.Y - iconLast.Y) / scale;
            double step = Length(mdx, mdy);
            iconDist += step;
            iconLast = p;
            double rawSpeed = step / Math.Max(.001, dt);
            iconSpeed += (rawSpeed - iconSpeed) * (1 - Math.Exp(-dt / .06));
            if (step > .35) {
                double mix = 1 - Math.Exp(-dt / .08);
                double ux = mdx / step, uy = mdy / step;
                lastIconVelX += (ux - lastIconVelX) * mix;
                lastIconVelY += (uy - lastIconVelY) * mix;
                double vl = Length(lastIconVelX, lastIconVelY);
                if (vl > 1e-3) { lastIconVelX /= vl; lastIconVelY /= vl; }
                iconPauseTime = 0;
            } else if (iconSpeed < 35) {
                iconPauseTime += dt;
            }

            // Sector switching with angular hysteresis to avoid jitter on diagonal boundaries.
            double sdx = p.X - iconStrokeOrigin.X, sdy = p.Y - iconStrokeOrigin.Y;
            if (Length(sdx, sdy) >= 10 * scale) {
                iconStrokeOrigin = p;
                double ang = Math.Atan2(sdy, sdx);
                if (Math.Abs(AngleDelta(ang, carrySector * Math.PI / 4)) > Math.PI / 6) {
                    int nextSector = (int)Math.Round(ang * 4 / Math.PI) & 7;
                    if (nextSector != carrySector) {
                        Array.Copy(carryBlended, carryPrev, J.Length);
                        double curCx = p.X - iconInfo.GrabOffset.X;
                        double curCy = p.Y - iconInfo.GrabOffset.Y;
                        carryPrevOffX = carryAnchorX - curCx;
                        carryPrevOffY = carryAnchorY - curCy;
                        carryPrevOpen = Open;
                        carryPrevExpr = Expression;
                        carryTurnLeg = ((nextSector - carrySector + 8) % 8 <= 4) ? 8 : 13;
                        carryTurnFrom = carryYaw;
                        carrySector = nextSector;
                        carryTurnLeft = .18;
                    }
                }
            }

            // Effort, fast-cling rush, and Recycle Bin proximity warning.
            double targetEffort = Smooth((iconSpeed - 30) / 380);
            carryEffort += (targetEffort - carryEffort) * (1 - Math.Exp(-dt / (targetEffort > carryEffort ? .07 : .16)));
            double targetFast = Smooth((iconSpeed - 720) / 260);
            carryFast += (targetFast - carryFast) * (1 - Math.Exp(-dt / (targetFast > carryFast ? .08 : .18)));
            carryBeat += dt / MotionTempo / (.68 - .32 * carryEffort);
            carryEntry = Math.Min(1, carryEntry + dt / (.14 - .06 * carryFast));
            carryTurnLeft = Math.Max(0, carryTurnLeft - dt);

            double iconCx = p.X - iconInfo.GrabOffset.X;
            double iconCy = p.Y - iconInfo.GrabOffset.Y;
            double boxW, boxH;
            ComputeParcelBounds(scale, out boxW, out boxH);
            double hw = boxW * scale;
            double hh = boxH * scale;

            // Advance packing -> carrying state. Keep the box tightly centered and mostly
            // upright on fast drags (expanding slightly along the motion axis) so Explorer's
            // upright dragged icon never peeks out behind the parcel corners or edges.
            ParcelX = iconCx;
            ParcelY = iconCy;
            ParcelHalfW = (float)boxW;
            ParcelHalfH = (float)boxH;
            ParcelSpeed = (float)Smooth((iconSpeed - 260) / 640);
            ParcelVelX = (float)lastIconVelX;
            ParcelVelY = (float)lastIconVelY;
            if (packAge >= 0) {
                double packSpeed = 1.0 + .6 * Smooth((iconSpeed - 350) / 500);
                packAge += dt * packSpeed;
                if (packAge >= .22) {
                    packAge = -1;
                    ParcelStage = 2;
                    ParcelProgress = 1;
                } else {
                    ParcelStage = 1;
                    ParcelProgress = (float)(packAge / .22);
                }
            } else {
                ParcelStage = 2;
                ParcelProgress = 1;
            }
            double targetTilt = lastIconVelX * Smooth(iconSpeed / 500) * .075;
            if (recycleWarn > .05) targetTilt += Math.Sin(clock * 28) * .09 * recycleWarn;
            ParcelTilt += (float)((ClampAngle(targetTilt, .11) - ParcelTilt) * (1 - Math.Exp(-dt / .07)));
            ParcelBob = (float)(Math.Sin(carryBeat * Math.PI * 2) * (.65 + .65 * carryEffort) * (1 - recycleWarn * .5));

            bool nearTrash = false;
            double trashPushX = 0, trashPushY = 0;
            if (!iconInfo.IsRecycleBin && iconInfo.HasRecycleBin) {
                double rcx = iconInfo.RecycleRect.Left + iconInfo.RecycleRect.Width * .5;
                double rcy = iconInfo.RecycleRect.Top + iconInfo.RecycleRect.Height * .5;
                double warnRadius = Math.Max(iconInfo.RecycleRect.Width, iconInfo.RecycleRect.Height) * 1.45 + 34 * scale;
                double td = Length(iconCx - rcx, iconCy - rcy);
                nearTrash = td <= warnRadius;
                if (nearTrash && td > 1) {
                    trashPushX = (iconCx - rcx) / td;
                    trashPushY = (iconCy - rcy) / td;
                }
                if (nearTrash && !wasNearRecycle) {
                    TriggerAlert();
                    TriggerRecycleBubble();
                }
                wasNearRecycle = nearTrash;
            }
            recycleWarn += ((nearTrash ? 1 : 0) - recycleWarn) * (1 - Math.Exp(-dt / .08));
            if (recycleWarn < .002 && !nearTrash) recycleWarn = 0;

            // Sample 3D carry rig and anchor paws directly to the dragged icon's outer edge.
            Joint anchor, expr;
            float open;
            SampleCarry(carrySector, carryEffort * (1 - recycleWarn * .5), carryFast * (1 - recycleWarn),
                carryBeat % 1, carryRaw, out anchor, out open, out expr);

            double edgeX, edgeY;
            CarryEdgePoint(carrySector, carryFast * (1 - recycleWarn), iconCx, iconCy, hw, hh, scale, out edgeX, out edgeY);
            edgeX += trashPushX * 10 * scale * recycleWarn;
            edgeY += trashPushY * 8 * scale * recycleWarn;

            double goalX = Bound(edgeX - anchor.X * scale, bounds.Left + 40 * scale, bounds.Right - 40 * scale);
            double goalY = Bound(edgeY - Project(anchor) * scale, bounds.Top + 92 * scale, bounds.Bottom - 22 * scale);

            // Apply sector-turn crossfade in the rotating body frame (just like Tug TurnGrip) so
            // 180-degree reversals rotate smoothly around the front without collapsing spine/head/tail!
            double targetCarryYaw = CarryYaw(carrySector);
            if (carryTurnLeft > 0) {
                double u = 1 - carryTurnLeft / .18;
                float tw = (float)Smooth(u);
                carryYaw = carryTurnFrom + (targetCarryYaw - carryTurnFrom) * tw;
                double dFrom = carryYaw - carryTurnFrom, dTo = carryYaw - targetCarryYaw;
                for (int k = 0; k < J.Length; k++) {
                    if (k >= TailBase && k <= TailTip) {
                        carryTailFrom[k] = Twist(carryPrev[k], dFrom);
                        carryTailTo[k] = Twist(carryRaw[k], dTo);
                    } else {
                        J[k] = k < EarStart
                            ? Joint.Mix(Twist(carryPrev[k], dFrom), Twist(carryRaw[k], dTo), tw)
                            : Joint.Mix(carryPrev[k], carryRaw[k], tw);
                    }
                }
                BlendTailSegmentChain(J, carryTailFrom, carryTailTo, tw);
                float lift = (float)(7 * Math.Sin(Math.PI * u));
                J[carryTurnLeg + 1].Y += lift * .5f;
                J[carryTurnLeg + 2].Y += lift;
                J[carryTurnLeg + 3].Y += lift;
                Open = carryPrevOpen + (open - carryPrevOpen) * tw;
                Expression = Joint.Mix(carryPrevExpr, expr, tw);
                double targetOffX = goalX - iconCx, targetOffY = goalY - iconCy;
                goalX = Bound(iconCx + carryPrevOffX + (targetOffX - carryPrevOffX) * tw,
                    bounds.Left + 40 * scale, bounds.Right - 40 * scale);
                goalY = Bound(iconCy + carryPrevOffY + (targetOffY - carryPrevOffY) * tw,
                    bounds.Top + 92 * scale, bounds.Bottom - 22 * scale);
            } else {
                carryYaw = targetCarryYaw;
                Array.Copy(carryRaw, J, J.Length);
                Open = open;
                Expression = expr;
            }
            // Snapshot the post-turn-blend state so rapid consecutive reversals never snap.
            Array.Copy(J, carryBlended, J.Length);
            carryAnchorX = goalX;
            carryAnchorY = goalY;

            // Smooth entry blend in the rotating body frame so entering from an opposing angle never pancakes.
            float ew = (float)Smooth(carryEntry);
            if (ew < 1) {
                double entryDelta = AngleDelta(carryYaw, carryEntryYaw);
                for (int k = 0; k < J.Length; k++) {
                    if (k >= TailBase && k <= TailTip) {
                        carryTailFrom[k] = Twist(carryEntryPose[k], entryDelta * ew);
                        carryTailTo[k] = Twist(J[k], entryDelta * (ew - 1));
                    } else {
                        J[k] = k < EarStart
                            ? Joint.Mix(Twist(carryEntryPose[k], entryDelta * ew), Twist(J[k], entryDelta * (ew - 1)), ew)
                            : Joint.Mix(carryEntryPose[k], J[k], ew);
                    }
                }
                BlendTailSegmentChain(J, carryTailFrom, carryTailTo, ew);
                Open = carryEntryOpen + (Open - carryEntryOpen) * ew;
                Expression = Joint.Mix(carryEntryExpr, Expression, ew);
                double startX = iconCx + carryEntryOffX;
                double startY = iconCy + carryEntryOffY;
                X = Bound(startX + (goalX - startX) * ew, bounds.Left + 40 * scale, bounds.Right - 40 * scale);
                Y = Bound(startY + (goalY - startY) * ew, bounds.Top + 92 * scale, bounds.Bottom - 22 * scale);
            } else {
                X = goalX;
                Y = goalY;
            }

            // Expose the muzzle slightly toward the viewer on side pushes so the effort smile reads clearly.
            double cyaw = carryYaw;
            yaw = heading = cyaw;
            double expose = -cyaw * (.18 + .12 * carryEffort) * ew;
            if (Math.Abs(expose) > 1e-3)
                for (int k = 5; k <= 7; k++) J[k] = Twist(J[k], expose);

            // Pause panting & Recycle Bin nervous expression override.
            float pause = ew * (float)(1 - carryEffort) * (float)(1 - carryFast);
            if (pause > .05f) {
                float br = (float)Math.Sin(clock * 6.5);
                for (int k = 2; k <= 4; k++) J[k].Y += pause * br * .9f;
            }
            if (recycleWarn > .05) {
                Expression.X *= (float)(1 - recycleWarn);
                Expression.Y = Math.Max(Expression.Y, (float)(.25 * recycleWarn));
                Open = (float)(Open + (1.16 - Open) * recycleWarn);
            }
            Attention = (float)((1 - carryEffort * .85) * (1 - carryFast) * (1 - recycleWarn * .5));
            Run = (float)carryFast;
            Hold(p, scale);
        }

        void StepIconTumble(Point p, double dt, double scale, Rectangle bounds)
        {
            clock += dt;
            double u = 1 - iconTumble / iconTumbleTotal;
            iconTumble = Math.Max(0, iconTumble - dt);
            double move = 2 * (1 - u) * tumbleSlide / iconTumbleTotal * dt;
            X = Bound(X + tumbleDirX * move * scale, bounds.Left + 40 * scale, bounds.Right - 40 * scale);
            Y = Bound(Y + tumbleDirY * move * scale, bounds.Top + 92 * scale, bounds.Bottom - 22 * scale);
            Pose(clock / 4, phase, tumbleYaw, 0, 0);
            float w = (float)(Smooth(u / .14) * Smooth((1 - u) / .16));
            Apply(Roll, u, tumbleYaw, w);
            Lift = (float)(12 * Math.Sin(Math.PI * u));
            if (u > .72) {
                brakeFx = Math.Max(brakeFx, .55 * (1 - (u - .72) / .28));
                brakeDirX = tumbleDirX;
                brakeDirY = tumbleDirY;
            }
            if (iconTumble <= 0) {
                yaw = heading = tumbleYaw;
                hasSmoothTail = false;
                Hold(p, scale);
                cooldown = Math.Max(cooldown, .25);
                earTwitchAge = 0;
                earTwitchSide = random.Next(2);
            }
        }

        void UpdateLiveliness(Point p, double now, double dt, double scale)
        {
            // 1. Micro-FX & parcel unpack timers
            if (!iconDrag && (ParcelStage == 1 || ParcelStage == 2)) {
                ParcelStage = 3;
                unpackAge = 0;
                ParcelProgress = 0;
                packAge = -1;
                ParcelFlingUnpack = true;
            }
            if (ParcelStage == 3 && unpackAge >= 0) {
                double dur = ParcelFlingUnpack ? .48 : .54;
                unpackAge += dt;
                ParcelTilt *= (float)Math.Exp(-dt / .09);
                ParcelBob = 0;
                if (unpackAge >= dur) {
                    ParcelStage = 0;
                    ParcelProgress = 0;
                    unpackAge = -1;
                    ParcelFlingUnpack = false;
                } else {
                    ParcelProgress = (float)(unpackAge / dur);
                }
            }
            if (alertAge >= 0) {
                alertAge += dt;
                if (alertAge >= .48) { alertAge = -1; alertFx = 0; }
                else alertFx = Smooth(alertAge / .09) * (1 - Smooth((alertAge - .26) / .22));
            }
            if (happyAge >= 0) {
                happyAge += dt;
                if (happyAge >= 1.15) { happyAge = -1; happyFx = 0; }
                else happyFx = Smooth(happyAge / .16) * (1 - Smooth((happyAge - .75) / .40));
            }
            if (iconCelebrate > 0) iconCelebrate = Math.Max(0, iconCelebrate - dt / 1.0);
            if (iconBubbleAge >= 0) {
                iconBubbleAge += dt;
                if (iconBubbleAge >= 1.05) { iconBubbleAge = -1; iconBubble = 0; }
                else {
                    iconBubble = Smooth(iconBubbleAge / .12) * (1 - Smooth((iconBubbleAge - .68) / .37));
                    if (Meow <= 0 && LifeFx.Z <= 0) BubbleFrame = (int)(iconBubbleAge * 7) % 3;
                }
            }
            if (playBubbleCooldown > 0) playBubbleCooldown = Math.Max(0, playBubbleCooldown - dt);
            if (recycleBubbleCooldown > 0) recycleBubbleCooldown = Math.Max(0, recycleBubbleCooldown - dt);
            if (petBubbleCooldown > 0) petBubbleCooldown = Math.Max(0, petBubbleCooldown - dt);
            if (trillCooldown > 0) trillCooldown = Math.Max(0, trillCooldown - dt);
            if (chatterCooldown > 0) chatterCooldown = Math.Max(0, chatterCooldown - dt);
            if (chatterAge >= 0) {
                chatterAge += dt;
                if (chatterAge >= .36) chatterAge = -1;
            }
            if (headShakeAge >= 0) {
                headShakeAge += dt;
                if (headShakeAge >= HeadShakeDuration) headShakeAge = -1;
            }
            double targetPetLevel = (petActive || petLingerTime > 0) ? 1.0 : 0.0;
            petLevel += (targetPetLevel - petLevel) * (1 - Math.Exp(-dt / (targetPetLevel > petLevel ? .12 : .24)));
            if (petLevel < .004 && targetPetLevel == 0) petLevel = 0;

            double targetS1 = petActive ? Smooth((petTotalTime - 2.2) / .65) : (petLingerTime > 0 ? petStage1 : 0);
            double targetS2 = petActive ? Smooth((petTotalTime - 5.2) / .85) : (petLingerTime > 0 ? petStage2 : 0);
            double targetS3 = petActive ? Smooth((petTotalTime - 8.5) / 1.00) : (petLingerTime > 0 ? petStage3 : 0);
            double stageOutTau = (petAfterglowAge >= 0 || petStretchAge >= 0) ? .15 : .30;
            petStage1 += (targetS1 - petStage1) * (1 - Math.Exp(-dt / (targetS1 > petStage1 ? .22 : stageOutTau)));
            petStage2 += (targetS2 - petStage2) * (1 - Math.Exp(-dt / (targetS2 > petStage2 ? .22 : stageOutTau)));
            petStage3 += (targetS3 - petStage3) * (1 - Math.Exp(-dt / (targetS3 > petStage3 ? .22 : stageOutTau)));
            if (petStage1 < .004 && targetS1 == 0) petStage1 = 0;
            if (petStage2 < .004 && targetS2 == 0) petStage2 = 0;
            if (petStage3 < .004 && targetS3 == 0) petStage3 = 0;

            double deepFreq = (breed.Kind == AnimalKind.Dog ? 9.5 : breed.Kind == AnimalKind.Hamster ? 5.2 : 4.2) * (1.0 - .65 * petStage3);
            if (petStage1 > .01 || petStage2 > .01) petDeepPhase += dt * deepFreq;
            if (petDeepPhase > Math.PI * 200) petDeepPhase -= Math.PI * 200;

            if (petAfterglowAge >= 0) {
                petAfterglowAge += dt;
                if (petAfterglowAge >= 1.45) { petAfterglowAge = -1; petAfterglow = 0; }
                else petAfterglow = Smooth(petAfterglowAge / .16) * (1 - Smooth((petAfterglowAge - 1.05) / .40));
            }
            if (petStretchAge >= 0) {
                petStretchAge += dt;
                if (petStretchAge >= .58) { petStretchAge = -1; petStretch = 0; }
                else petStretch = Smooth(petStretchAge / .16) * (1 - Smooth((petStretchAge - .32) / .26));
            }

            double targetPurr = Sleeping ? .58 : 0;
            if (petLevel > .04) {
                double swell = Math.Min(1.0, .48 + .38 * petLevel * (.75 + .25 * Smooth(petTotalTime / 1.4)) + .16 * petStage2 + .12 * petStage3);
                targetPurr = Math.Max(targetPurr, swell);
            }
            purrLevel += (targetPurr - purrLevel) * (1 - Math.Exp(-dt / (targetPurr > purrLevel ? .18 : .32)));
            if (purrLevel < .005 && targetPurr == 0) purrLevel = 0;
            if (playBubbleAge >= 0) {
                playBubbleAge += dt;
                if (playBubbleAge >= .92) { playBubbleAge = -1; playBubble = 0; }
                else {
                    playBubble = Smooth(playBubbleAge / .11) * (1 - Smooth((playBubbleAge - .58) / .34));
                    if (Meow <= 0 && LifeFx.Z <= 0 && iconBubble <= 0) BubbleFrame = (int)(playBubbleAge * 7) % 3;
                }
            }
            double targetSweat = iconDrag ? Math.Max(carryFast, recycleWarn * .85) : 0;
            if (Pulling && effort > .62)
                targetSweat = Math.Max(targetSweat, Smooth((effort - .62) / .38) * .85);
            sweatFx += (targetSweat - sweatFx) * (1 - Math.Exp(-dt / (targetSweat > sweatFx ? .08 : .22)));
            if (sweatFx < .01 && targetSweat == 0) sweatFx = 0;

            if (brace > .22 && !recoil) {
                brakeFx = Math.Max(brakeFx, Smooth((brace - .22) / .45));
                brakeDirX = impulseX; brakeDirY = impulseY;
            } else if (brakeFx > 0) {
                brakeFx = Math.Max(0, brakeFx - dt / .22);
            }

            // 2. Calm/curiosity context
            bool awakeCalm = !Stunned && !Pulling && iconTumble <= 0 && dodging <= 0 && rolling <= 0 && !striking &&
                (Resting || activity == Activity.Sit || activity == Activity.Watch ||
                 winPerchStage == WindowPerchStage.Perched ||
                 (iconDrag && iconPauseTime > .18 && recycleWarn < .1));
            double distToPointer = Length((p.X - X) / scale, (p.Y - Y) / scale + 26);
            if (awakeCalm && distToPointer < WatchRadius * 1.15) calmWatchTime += dt;
            else calmWatchTime = Math.Max(0, calmWatchTime - dt * 2);

            if (speed > 140) curiousAfterStop = .95;
            else if (curiousAfterStop > 0) curiousAfterStop = Math.Max(0, curiousAfterStop - dt);
            if (Math.Abs(p.X - X) > 8 * scale) tiltSign = p.X >= X ? 1 : -1;

            // 3. Natural randomized blink, slow affectionate blink, and emotional eye widening
            bool clipOwnsEyes = (breed.Kind!=AnimalKind.Cat && rolling>0) || Stunned || Pulling || iconTumble > 0 || (iconDrag && (carryEffort > .2 || carryFast > .1 || recycleWarn > .1)) ||
                activity == Activity.Sleep || activity == Activity.Lie || activity == Activity.Wake ||
                activity == Activity.Startle || activity == Activity.Daily || activity == Activity.Rub ||
                activity == Activity.Greet;
            liveEye = true;
            if (clipOwnsEyes) {
                liveOpen = Open;
                slowBlinkSmile = 0;
                eyeWiden = 0;
            } else {
                if (blinkAge >= 0) {
                    blinkAge += dt;
                    if (blinkAge >= blinkDuration) {
                        blinkAge = -1;
                        blinkSlow = false;
                        if (blinkDoubleQueued) {
                            blinkDoubleQueued = false;
                            blinkTimer = .13;
                        } else {
                            blinkTimer = 2.4 + random.NextDouble() * 3.4;
                        }
                    }
                } else {
                    blinkTimer -= dt;
                    if (blinkTimer <= 0 && Meow <= 0 && dodging <= 0 && rolling <= 0) {
                        blinkAge = 0;
                        double slowWait = 2.6 - 1.4 * MoodAffection;
                        double slowChance = .22 + .50 * MoodAffection;
                        blinkSlow = calmWatchTime > slowWait && random.NextDouble() < slowChance;
                        blinkDuration = blinkSlow ? (.48 + .16 * MoodSleepiness) : (.14 + .04 * MoodSleepiness);
                        blinkDoubleQueued = !blinkSlow && random.NextDouble() < (.14 + .12 * MoodEnergy);
                    }
                }
                double blinkFactor = 1;
                if (blinkAge >= 0) {
                    double u = blinkAge / blinkDuration;
                    if (blinkSlow) {
                        double shut = Smooth(u / .34) * (1 - Smooth((u - .60) / .40));
                        blinkFactor = 1 - shut * .92;
                    } else {
                        double shut = Math.Sin(Math.PI * u);
                        blinkFactor = Math.Max(0, 1 - shut * 1.18);
                    }
                }
                double targetSmile = blinkSlow && blinkAge >= 0 ? .28 * (1 - blinkFactor) : 0;
                slowBlinkSmile += (targetSmile - slowBlinkSmile) * (1 - Math.Exp(-dt / .06));

                double targetWiden = 0;
                if (dodging > 0 && fast) targetWiden = .18;
                else if (activity == Activity.Bat) targetWiden = .14;
                else if (arcBoost > .15) targetWiden = .14 * arcBoost;
                else if (Run > .3) targetWiden = .12 * Smooth((Run - .3) / .7);
                if (activeControl == ControlKind.Button) targetWiden = Math.Max(targetWiden, .12 * controlBlend);
                else if (activeControl == ControlKind.Slider) targetWiden = Math.Max(targetWiden, (sliderDragging ? .18 : .13) * controlBlend);
                if (!awakeCalm && MoodExcitement > .55) targetWiden += .04 * Smooth((MoodExcitement - .55) / .45);
                eyeWiden += (targetWiden - eyeWiden) * (1 - Math.Exp(-dt / .06));
                double drowsyDroop = (awakeCalm && Meow <= 0 && MoodSleepiness > .62)
                    ? .38 * Smooth((MoodSleepiness - .62) / .38) : 0;
                double petSquint = petLevel > .02 ? (.52 * Smooth(petLevel) + .42 * Smooth(petStage3)) : 0;
                double napDroop = (winPerchStage == WindowPerchStage.Perched && winNapWeight > .02)
                    ? .74 * Smooth(winNapWeight) : 0;
                double fsDroop = (fullscreenQuiet && Resting) ? .26 : 0;
                double musicDroop = (awakeCalm && musicStage > .15) ? .34 * Smooth(musicStage) : 0;
                double rollSquint = (rolling > 0 && rollVisWeight > .02f)
                    ? .76 * Smooth(Math.Max(0, Math.Sin(Math.PI * (rotation - Math.Floor(rotation)))) / .48) * rollVisWeight : 0;
                double droop = Math.Max(Math.Max(Math.Max(drowsyDroop, petSquint), Math.Max(napDroop, Math.Max(fsDroop, musicDroop))), rollSquint);
                liveOpen = Math.Max(.14, 1 + eyeWiden - droop) * blinkFactor;
            }

            // 4. Curious head tilt (roll)
            double targetRoll = 0;
            bool allowTilt = !clipOwnsEyes && Meow <= 0 && dodging <= 0 && rolling <= 0 && !striking;
            if (allowTilt) {
                double curiousScale = (.75 + .45 * MoodCuriosity) * breed.TiltScale;
                if (iconDrag && iconPauseTime > .18)
                    targetRoll = tiltSign * .19 * curiousScale * Smooth((iconPauseTime - .18) / .22);
                else if (activeControl == ControlKind.Link && controlBlend > .05)
                    targetRoll = tiltSign * .22 * curiousScale * controlBlend;
                else if (activeControl == ControlKind.Input && controlBlend > .05)
                    targetRoll = tiltSign * (.13 + .032 * Math.Sin(typingSwayPhase * .72) * typingEnergy) * curiousScale * controlBlend;
                else if (activity == Activity.Watch)
                    targetRoll = (Math.Abs(GazeX) > .08 ? Math.Sign(GazeX) : tiltSign) * .16 * curiousScale * Smooth(elapsed / .22);
                else if (activity == Activity.Ready)
                    targetRoll = batDirection * .11 * curiousScale;
                else if (petAfterglow > .05)
                    targetRoll = tiltSign * .22 * Smooth(petAfterglow) * breed.TiltScale;
                else if (Resting && curiousAfterStop > 0 && Math.Abs(GazeX) > .15)
                    targetRoll = Math.Sign(GazeX) * .12 * curiousScale * Smooth(curiousAfterStop / .45);
            }
            neckRoll += (targetRoll - neckRoll) * (1 - Math.Exp(-dt / .14));
            if (Math.Abs(neckRoll) < .001 && targetRoll == 0) neckRoll = 0;

            // 5. Radar ears: idle single-ear twitch, airplane ears, and hunting/alert perk
            if (awakeCalm && Meow <= 0) {
                if (earTwitchAge >= 0) {
                    earTwitchAge += dt;
                    if (earTwitchAge >= .18) {
                        earTwitchAge = -1;
                        earTwitchTimer = (1.8 + (1 - MoodCuriosity) * 1.6 + random.NextDouble() * 3.2) / Math.Max(.7, breed.EarLiveliness);
                    }
                } else {
                    earTwitchTimer -= dt;
                    if (earTwitchTimer <= 0) {
                        earTwitchAge = 0;
                        earTwitchSide = random.Next(2);
                    }
                }
            } else if (earTwitchAge >= 0) {
                earTwitchAge += dt;
                if (earTwitchAge >= .18) earTwitchAge = -1;
            }
            double targetBack = (dodging > 0 && fast) ? 1.0
                : recycleWarn > .1 ? recycleWarn
                : (!Living && !iconDrag && !Stunned && !Pulling && iconTumble <= 0 ? .75 * Smooth((Run - .35) / .65) : 0);
            earBack += (targetBack - earBack) * (1 - Math.Exp(-dt / .07));

            double targetPerk = (activity == Activity.Ready || activity == Activity.Bat) ? .85
                : (activeControl == ControlKind.Button || activeControl == ControlKind.Slider) && controlBlend > .1 ? .85 * controlBlend
                : (iconDrag && carryFast < .3 && recycleWarn < .1) ? .65 * (1 - carryEffort * .4)
                : arcBoost > 0 ? .8 * arcBoost : 0;
            earPerk += (targetPerk - earPerk) * (1 - Math.Exp(-dt / .07));

            // 6. Subtle chest/head breathing while calm
            double targetBreath = awakeCalm && Meow <= 0 ? 1 : 0;
            breathLevel += (targetBreath - breathLevel) * (1 - Math.Exp(-dt / .18));

            // 7. Tail inertia on turns + hunting/cheerful mood sway
            double targetLag = (!Living && !iconDrag && !Stunned && !Pulling && iconTumble <= 0 && rolling <= 0 && !striking && Meow <= 0)
                ? ClampAngle(-yawRate * .065, .44) : 0;
            tailLag += (targetLag - tailLag) * (1 - Math.Exp(-dt / .08));
            if (Math.Abs(tailLag) < .002 && targetLag == 0) tailLag = 0;

            double targetAmp = 0, freq = 4.2;
            if (Meow <= 0 && !Stunned && !Pulling && iconTumble <= 0 && rolling <= 0 && dodging <= 0 && !striking && !clipOwnsEyes) {
                if (iconCelebrate > .05) {
                    targetAmp = .42 * iconCelebrate;
                    freq = 10.5;
                } else if (iconDrag && iconPauseTime > .18) {
                    targetAmp = .18;
                    freq = 4.2;
                } else if (activity == Activity.Ready || activity == Activity.Bat) {
                    targetAmp = .24;
                    freq = 5.2;
                } else if (activity == Activity.Watch) {
                    targetAmp = .18;
                    freq = 3.4;
                } else if (awakeCalm && MoodExcitement > .65) {
                    targetAmp = .14 * Smooth((MoodExcitement - .65) / .35);
                    freq = 4.4;
                }
            }
            if (targetAmp > 0) {
                targetAmp *= .80 + .55 * MoodExcitement;
                freq *= .85 + .40 * MoodExcitement;
            }
            tailMoodAmp += (targetAmp - tailMoodAmp) * (1 - Math.Exp(-dt / .12));
            if (tailMoodAmp > .002) tailMoodPhase += dt * freq;
            else tailMoodAmp = 0;
            UpdateControlInteract(p, dt, scale);
            if (activeControl == ControlKind.Button && buttonWiggle > .60 && chatterCooldown <= 0 && chatterAge < 0 && !Stunned && Meow <= 0)
                TriggerChatter();
            UpdateMusicRhythm(dt);
            UpdateBiomechanics(p, dt, scale);
        }

        // Overlay expressive secondary motion on the presentation copy only.
        void ApplyLivelinessPose(ref Joint expression)
        {
            float mask = Meow > .05f ? 0 : 1 - Meow * 20f;
            if (!liveEye) {
                ApplyBiomechanicsPose(mask, ref expression);
                return;
            }
            if (!Pulling && !Stunned && iconTumble <= 0) {
                double moodSmile = (breathLevel > .3 && MoodAffection > .65)
                    ? .20 * Smooth((MoodAffection - .65) / .35) : 0;
                float happyBoost = (float)Math.Max(Math.Max(slowBlinkSmile, moodSmile), iconCelebrate * .85);
                if (happyBoost > 0 && recycleWarn < .1) expression.X = Math.Max(expression.X, happyBoost);
                if (iconCelebrate > .35) {
                    expression.Y = Math.Max(expression.Y, (float)((iconCelebrate - .35) * .95));
                    // Turn the muzzle slightly toward the viewer during drop celebration so the happy smile reads clearly.
                    if (Meow <= .05f) {
                        double turn = -.56 * displayed[7].X / .8 * Smooth((iconCelebrate - .35) / .45);
                        float tc = (float)Math.Cos(turn), ts = (float)Math.Sin(turn);
                        for (int k = 5; k <= 7; k++) displayed[k] = Rotate(displayed[k], tc, ts);
                    }
                }
            }

            // Nervous head shake when dragging an icon close to the Recycle Bin.
            if (iconDrag && recycleWarn > .05 && Meow <= .05f) {
                double shake = Math.Sin(clock * 24) * .16 * recycleWarn;
                float sc = (float)Math.Cos(shake), ss = (float)Math.Sin(shake);
                for (int k = 5; k <= 7; k++) displayed[k] = Rotate(displayed[k], sc, ss);
            }

            if (earTwitchAge >= 0 && mask > .01f) {
                float tw = mask * breed.EarLiveliness * (float)Math.Pow(Math.Sin(Math.PI * Math.Min(1, earTwitchAge / .18)), 2);
                displayed[EarStart + earTwitchSide].Y += .32f * tw;
                displayed[EarStart + earTwitchSide].X -= .08f * tw;
            }
            float back = (float)earBack * mask, perk = (float)earPerk * mask;
            if (back > .001f || perk > .001f) {
                for (int i = EarStart; i < J.Length; i++) {
                    displayed[i].X += .28f * back - .24f * perk;
                    displayed[i].Y += .32f * back - .07f * perk;
                }
            }
            ApplyBiomechanicsPose(mask, ref expression);
        }
    }
}
