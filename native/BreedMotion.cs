using System;
using System.Drawing;

namespace CatCursorLite
{
    // Organic feline biomechanics & breed-specific motion layer.
    // All pose refinements run strictly on the presentation copy (displayed[]) inside FacePose,
    // leaving planted feet anchored on the ground, bone lengths invariant, and every interaction,
    // gaze, ear, and timing contract 100% preserved.
    sealed partial class Motion
    {
        // 2nd-order elastic landing/braking cushion spring + ear follow-through spring
        double settlePos, settleVel;
        double earBouncePos, earBounceVel;
        double tailWhipPos, tailWhipVel;
        double bioBank, bioPitch, bioWaddle, bioBlend = 1;
        double pupilDilation = .52;
        double bioWavePhase, bioTipTimer = 1.6, bioTipAge = -1, bioTipSign = 1;
        double earFocusL, earFocusR;
        double idleShiftPhase, breathPhase;

        // Edge-detection history for impulses
        double bioPrevSpeed, bioPrevRolling, bioPrevDodging, bioPrevTumble;
        float bioPrevLift, bioPrevImpact;
        double bioPrevCursorX, bioPrevCursorY;
        bool bioHasCursor;

        // Read-only telemetry for automated biomechanics verification
        internal double BioBankAngle { get { return bioBank; } }
        internal double BioSettleOffset { get { return settlePos; } }
        internal double BioWaddleAngle { get { return bioWaddle; } }
        public float PupilDilation { get { return (float)pupilDilation; } }

        void ClearBiomechanics()
        {
            settlePos = settleVel = 0;
            earBouncePos = earBounceVel = 0;
            tailWhipPos = tailWhipVel = 0;
            bioBank = bioPitch = bioWaddle = 0;
            bioBlend = 1;
            pupilDilation = .52;
            bioWavePhase = 0;
            bioTipTimer = 1.6; bioTipAge = -1; bioTipSign = 1;
            earFocusL = earFocusR = 0;
            idleShiftPhase = breathPhase = 0;
            bioPrevSpeed = bioPrevRolling = bioPrevDodging = bioPrevTumble = 0;
            bioPrevLift = bioPrevImpact = 0;
            bioHasCursor = false;
        }

        static double ClampD(double v, double lo, double hi)
        {
            return v < lo ? lo : v > hi ? hi : v;
        }

        // Rotate vector v around unit axis u by angle (Rodrigues' formula).
        static Joint RotateAround(Joint v, Joint u, float c, float s)
        {
            float d = (float)Dot(u, v);
            Joint cr = Joint.Cross(u, v);
            return v * c + cr * s + u * (d * (1f - c));
        }

        void UpdateBiomechanics(Point p, double dt, double scale)
        {
            BreedSpec b = breed;
            double subDt = Math.Min(.033, Math.Max(.001, dt));

            // 1. Detect physical impulses (landings, takeoff push-off, abrupt stop, paw tap recoil).
            bool landedJump = bioPrevLift > 1.5f && Lift <= 1.5f;
            bool endedRoll = bioPrevRolling > 0 && rolling <= 0;
            bool endedTumble = bioPrevTumble > 0 && iconTumble <= 0;
            if (landedJump || endedRoll || endedTumble) {
                settleVel -= (landedJump ? 26.0 : 20.0) * b.SettleWeight;
                earBounceVel += 4.2 * b.EarLiveliness;
                if (endedTumble || (endedRoll && random.NextDouble() < .35)) TriggerHeadShake();
            }
            double accel = (speed - bioPrevSpeed) / subDt;
            if (!Living && !Pulling && !iconDrag && !Stunned && rolling <= 0 && dodging <= 0) {
                if (accel > 520 && bioPrevSpeed < 75 && speed > 65) {
                    // Brief crouch anticipation on sudden sprint takeoff
                    settleVel -= 14.0 * b.GaitBounce;
                } else if (bioPrevSpeed > 180 && speed < 55) {
                    // Forward-down cushion when braking into a halt
                    settleVel -= 18.0 * b.SettleWeight;
                    tailWhipVel -= Math.Sign(yawRate == 0 ? 1 : yawRate) * 2.4;
                }
            }
            if (Impact > .90f && bioPrevImpact < .50f) {
                settleVel -= 10.5 * b.SettleWeight;
                earBounceVel += 2.6 * b.EarLiveliness;
            }

            // Integrate damped harmonic settle spring (softly compresses torso & rebounds cleanly).
            double prevSettleVel = settleVel;
            double settleAcc = -210.0 * settlePos - 15.5 * settleVel;
            settleVel += settleAcc * subDt;
            settlePos = ClampD(settlePos + settleVel * subDt, -3.6, 2.0);
            if (Math.Abs(settlePos) < .004 && Math.Abs(settleVel) < .04) settlePos = settleVel = 0;

            // Secondary ear follow-through spring driven by vertical torso acceleration + gallop bounce.
            double vertImpulse = (settleVel - prevSettleVel) / subDt;
            double earDrive = ClampD(-vertImpulse * .0035, -3.5, 3.5) * b.EarLiveliness;
            if (moveWeight > .05 && runWeight > .15 && !Living && !Pulling && !iconDrag)
                earDrive += Math.Cos(phase * Math.PI * 2) * 1.4 * runWeight * b.GaitBounce * b.EarLiveliness;
            double earAcc = -290.0 * earBouncePos - 18.5 * earBounceVel + earDrive * 24.0;
            earBounceVel += earAcc * subDt;
            earBouncePos = ClampD(earBouncePos + earBounceVel * subDt, -.16, .18);
            if (Math.Abs(earBouncePos) < .001 && Math.Abs(earBounceVel) < .01) earBouncePos = earBounceVel = 0;

            // 2. Centrifugal corner banking (leans inward into curves with smooth breed-scaled tanh saturation!),
            //    sprint pitch, and natural walking waddle.
            bool locomotion = !Living && !Pulling && !iconDrag && !Stunned && rolling <= 0 && dodging <= 0 && iconTumble <= 0 && !striking;
            double speedFactor = Smooth((speed - 42) / 185);
            double maxBank = Math.Min(.24, .16 * b.BankFactor);
            double targetBank = locomotion ? Math.Tanh(-yawRate * speedFactor * .28) * maxBank : 0;
            bioBank += (targetBank - bioBank) * (1 - Math.Exp(-subDt / .065));
            if (Math.Abs(bioBank) < .0008 && targetBank == 0) bioBank = 0;

            double fwdPitchMask = Smooth((strideForwardDot + .15) / .55);
            double backCaution = Smooth((-strideForwardDot - .20) / .50) * moveWeight;
            double targetPitch = locomotion
                ? Smooth((speed - 85) / 230) * .085 * b.GaitBounce * fwdPitchMask
                  + ClampD(accel / 9500.0, -.05, .07) * fwdPitchMask
                  - .042 * backCaution
                : 0;
            bioPitch += (targetPitch - bioPitch) * (1 - Math.Exp(-subDt / .075));
            if (Math.Abs(bioPitch) < .0008 && targetPitch == 0) bioPitch = 0;

            double walkOnly = locomotion ? moveWeight * (1 - runWeight) * (1 - pivotWeight) : 0;
            double targetWaddle = Math.Sin(phase * Math.PI * 2) * .088 * walkOnly * b.WalkWaddle;
            bioWaddle += (targetWaddle - bioWaddle) * (1 - Math.Exp(-subDt / .05));
            if (Math.Abs(bioWaddle) < .0008 && walkOnly < .01) bioWaddle = 0;

            // 3. Acoustic micro-ear swivel when the pointer suddenly moves nearby.
            double targetL = 0, targetR = 0;
            if (bioHasCursor && !Stunned && !Pulling && !iconDrag && Meow <= .05f) {
                double cmx = (p.X - bioPrevCursorX) / Math.Max(.5, scale);
                double cmy = (p.Y - bioPrevCursorY) / Math.Max(.5, scale);
                double cSpeed = Length(cmx, cmy) / subDt;
                if (cSpeed > 260 && Length((p.X - X) / scale, (p.Y - Y) / scale) < 340) {
                    double side = (p.X - X) * Math.Cos(yaw) - (p.Y - Y) * Math.Sin(yaw);
                    double amt = Smooth((cSpeed - 260) / 520) * .16 * b.EarLiveliness;
                    if (side >= 0) targetL = amt; else targetR = amt;
                }
            }
            earFocusL += (targetL - earFocusL) * (1 - Math.Exp(-subDt / (targetL > earFocusL ? .035 : .20)));
            earFocusR += (targetR - earFocusR) * (1 - Math.Exp(-subDt / (targetR > earFocusR ? .035 : .20)));
            bioPrevCursorX = p.X; bioPrevCursorY = p.Y; bioHasCursor = true;

            // 4. Traveling S-wave tail clock, tip-whip spring, and hunter tip-flick bursts.
            double waveSpeed = (2.5 + 2.2 * MoodExcitement + 1.6 * moveWeight + (iconCelebrate > .05 ? 4.5 * iconCelebrate : 0))
                * b.TailWaveFreq;
            bioWavePhase += subDt * waveSpeed;
            if (bioWavePhase > Math.PI * 200) bioWavePhase -= Math.PI * 200;

            double whipDrive = locomotion ? ClampD(-yawRate * .055, -.42, .42) : 0;
            double whipAcc = -95.0 * (tailWhipPos - whipDrive) - 9.2 * tailWhipVel;
            tailWhipVel += whipAcc * subDt;
            tailWhipPos = ClampD(tailWhipPos + tailWhipVel * subDt, -.52, .52);
            if (Math.Abs(tailWhipPos) < .002 && Math.Abs(tailWhipVel) < .01 && whipDrive == 0)
                tailWhipPos = tailWhipVel = 0;

            bool focusWatch = !Stunned && !Pulling && !iconDrag && rolling <= 0 && dodging <= 0 &&
                (activity == Activity.Watch || activity == Activity.Ready || activity == Activity.Bat ||
                (Resting && calmWatchTime > .75));
            if (focusWatch) {
                if (bioTipAge >= 0) {
                    bioTipAge += subDt;
                    if (bioTipAge >= .44) {
                        bioTipAge = -1;
                        bioTipTimer = (1.3 + random.NextDouble() * 2.2) / Math.Max(.65, b.TailWaveFreq);
                    }
                } else {
                    bioTipTimer -= subDt;
                    if (bioTipTimer <= 0) {
                        bioTipAge = 0;
                        bioTipSign = -bioTipSign;
                    }
                }
            } else {
                bioTipAge = -1;
            }

            if (breathLevel > .15) idleShiftPhase += subDt * (.62 + .18 * MoodEnergy);
            breathPhase += subDt * (.36 + .14 * MoodEnergy);
            if (breathPhase >= 1.0) breathPhase -= Math.Floor(breathPhase);

            // Smooth crossfade for the presentation biomechanics/tail layer during dodge so entering
            // or exiting dodge never snaps Ragdoll/Calico tail lift; hard-zero on ball/tug/stun clips
            // so the biomechanics tail never pokes out of a tucked Roll/Spin ball.
            bool hardClip = Stunned || Pulling || iconTumble > 0 || rolling > 0;
            if (hardClip) {
                bioBlend = 0;
            } else {
                bool bioAllowed = dodging <= 0;
                double targetBio = bioAllowed ? 1.0 : 0.0;
                bioBlend += (targetBio - bioBlend) * (1 - Math.Exp(-subDt / (bioAllowed ? .12 : .055)));
                if (bioBlend < .003 && !bioAllowed) bioBlend = 0;
                if (bioBlend > .997 && bioAllowed) bioBlend = 1;
            }

            // Dynamic feline pupil dilation (narrow relaxed slit <-> wide round hunting "boba" pupil)
            double targetPupil = .46 + .16 * MoodCuriosity + .18 * MoodExcitement - .28 * MoodSleepiness;
            if (Run > .20f) targetPupil = Math.Max(targetPupil, .72 + .28 * Run);
            if (activeControl == ControlKind.Button && controlBlend > .15)
                targetPupil = Math.Max(targetPupil, .15 + .82 * controlBlend);
            else if (activeControl == ControlKind.Slider && sliderDragging)
                targetPupil = Math.Max(targetPupil, .92);
            else if (activeControl == ControlKind.Link && controlBlend > .15)
                targetPupil = Math.Max(targetPupil, .76);
            if (activity == Activity.Ready || activity == Activity.Bat || arcBoost > .15 ||
                excited > .20 || alertFx > .10 || recycleWarn > .15 || (dodging > 0 && fast))
                targetPupil = Math.Max(targetPupil, .94);
            if (petLevel > .10)
                targetPupil += (.22 - targetPupil) * Smooth(petLevel);
            else if (calmWatchTime > 1.6 && activeControl == ControlKind.None && alertFx < .05 && Run < .1f)
                targetPupil = Math.Min(targetPupil, .26 - .10 * MoodSleepiness);
            if (MoodSleepiness > .62 && breathLevel > .4 && alertFx < .05)
                targetPupil = Math.Min(targetPupil, .18);
            targetPupil = ClampD(targetPupil, .08, 1.0);
            double pTau = targetPupil > pupilDilation ? .08 : .32;
            pupilDilation += (targetPupil - pupilDilation) * (1 - Math.Exp(-subDt / pTau));

            bioPrevSpeed = speed;
            bioPrevLift = Lift;
            bioPrevRolling = rolling;
            bioPrevDodging = dodging;
            bioPrevTumble = iconTumble;
            bioPrevImpact = Impact;
        }

        // Apply feline spine flexibility, corner banking, elastic settle, vestibular head stabilization,
        // asymmetric breathing, ear follow-through, control-hover posture, and traveling 3D S-wave tail on displayed[] only.
        void ApplyBiomechanicsPose(float mask, ref Joint expression)
        {
            if (liveEye) mask *= (float)Smooth(bioBlend);
            else if (Stunned || Pulling || iconTumble > 0 || rolling > 0 || dodging > 0) return;
            if (mask <= .005f) return;

            BreedSpec b = breed;
            bool allowBody = !iconDrag && !Stunned && !Pulling && iconTumble <= 0 && rolling <= 0 &&
                (!Living || activity == Activity.Sit || activity == Activity.Watch ||
                activity == Activity.Turn || activity == Activity.Ready || activity == Activity.RubIn ||
                activity == Activity.RubOut || activity == Activity.Flight || activity == Activity.BackOff);

            // 1. Breed baseline posture carriage (elevates Siamese neck, grounds plush British stance, etc.)
            //    Applied smoothly even on static/Clip poses so every breed holds its signature silhouette!
            if (allowBody && Math.Abs(b.PostureLift) > .01f) {
                float lift = b.PostureLift * mask;
                displayed[2].Y += lift * .35f;
                displayed[3].Y += lift * .75f;
                displayed[4].Y += lift;
            }

            if (liveEye && allowBody) {
                // 2. Elastic landing/braking cushion + stride vertical step bounce + gallop spine arch
                float walkOnly = (float)(!Living ? moveWeight * (1 - runWeight) * (1 - pivotWeight) : 0);
                float gallop = (float)(!Living ? moveWeight * runWeight * (1 - pivotWeight) : 0);

                float s2 = (float)Math.Sin(phase * Math.PI * 2);
                float stepBob = -(s2 * s2) * 1.1f * walkOnly * b.GaitBounce;
                float spineArch = (float)Math.Sin(phase * Math.PI * 2) * 2.1f * gallop * b.GaitBounce;
                float cushion = (float)settlePos * mask;

                // Subtle asymmetric feline ribcage breathing (faster inhale 38%, relaxed sigh exhale 62%)
                // Uses integrated breathPhase (never clock*freq) so changing MoodEnergy never causes phase-jump jitter!
                float chestBreath = 0, headBreath = 0;
                if (breathLevel > .01) {
                    double cyc = breathPhase;
                    double cycHead = (breathPhase + .92) % 1.0;
                    double inChest = cyc < .38 ? Smooth(cyc / .38) : 1.0 - Smooth((cyc - .38) / .62);
                    double inHead = cycHead < .38 ? Smooth(cycHead / .38) : 1.0 - Smooth((cycHead - .38) / .62);
                    float amp = (float)(breathLevel * mask * .92 * b.BreathScale);
                    chestBreath = (float)(inChest - .45) * amp;
                    headBreath = (float)(inHead - .45) * amp * 1.05f;
                }

                // Gentle living idle weight shift so a stationary cat feels softly alive between blinks
                float idleShift = 0;
                if (breathLevel > .25 && !Living)
                    idleShift = (float)(Math.Sin(idleShiftPhase) * .68 * Smooth((breathLevel - .25) / .75) * mask * b.WalkWaddle);

                float dyPelvis = (cushion * .55f + stepBob * .75f - spineArch * .45f);
                float dyMid = (cushion * .85f + stepBob * .95f + spineArch * .95f + chestBreath * .45f);
                float dyChest = (cushion * 1.0f + stepBob * 1.0f + spineArch * .35f + chestBreath);
                float dyNeck = (cushion * .85f + stepBob * .80f + headBreath * .95f);
                float dyHead = (cushion * .65f + stepBob * .55f + headBreath);

                // Forward sprint pitch dips chest slightly and lengthens forward reach
                float pitchDip = (float)(bioPitch * mask * 14.0);
                dyChest -= pitchDip * .65f;
                dyNeck -= pitchDip * .45f;
                dyHead -= pitchDip * .25f;

                Joint rightAxis = new Joint((float)Math.Cos(yaw), 0f, -(float)Math.Sin(yaw));
                Joint fwdAxis = new Joint((float)Math.Sin(yaw), 0f, (float)Math.Cos(yaw));

                displayed[0].Y += dyPelvis;
                displayed[1].Y += dyMid;
                displayed[2].Y += dyChest;
                displayed[3].Y += dyNeck;
                displayed[4].Y += dyHead;

                if (Math.Abs(idleShift) > .002f) {
                    Joint sh = rightAxis * idleShift;
                    displayed[1] += sh * .55f;
                    displayed[2] += sh * .95f;
                    displayed[3] += sh * .85f;
                    displayed[4] += sh * .70f;
                }

                // Move shoulder/hip sockets & softly flex knees/elbows while leaving planted paws 100% locked!
                for (int n = 0; n < 4; n++) {
                    int k = 8 + n * 5;
                    float dy = n < 2 ? dyChest : dyPelvis;
                    displayed[k].Y += dy;
                    displayed[k + 1].Y += dy * .45f;
                    if (Math.Abs(idleShift) > .002f) {
                        Joint sh = rightAxis * (idleShift * (n < 2 ? .85f : .35f));
                        displayed[k] += sh;
                        displayed[k + 1] += sh * .42f;
                    }
                }

                // Keep tail rigidly attached to pelvis shift so every tail bone preserves its exact length
                if (Math.Abs(dyPelvis) > .001f) {
                    for (int k = TailBase; k <= TailTip; k++)
                        displayed[k].Y += dyPelvis;
                }

                // 3. Centrifugal corner banking + counter-phase stroll waddle around forward spine axis
                float totalRoll = (float)((bioBank + bioWaddle) * mask);
                if (Math.Abs(totalRoll) > .002f) {
                    Joint pivot = (displayed[0] + displayed[2]) * .5f;
                    float rc = (float)Math.Cos(totalRoll), rs = (float)Math.Sin(totalRoll);
                    for (int k = 0; k <= 4; k++) {
                        // Shoulders/chest lead slightly into the bank; pelvis follows softly
                        float w = k == 0 ? .55f : k == 1 ? .85f : 1.0f;
                        float cw = (float)Math.Cos(totalRoll * w), sw = (float)Math.Sin(totalRoll * w);
                        displayed[k] = pivot + RotateAround(displayed[k] - pivot, fwdAxis, cw, sw);
                    }
                    // Tilt shoulder/hip sockets and blend knees without detaching grounded paws
                    for (int n = 0; n < 4; n++) {
                        int k = 8 + n * 5;
                        float w = n < 2 ? .95f : .55f;
                        float cw = (float)Math.Cos(totalRoll * w), sw = (float)Math.Sin(totalRoll * w);
                        displayed[k] = pivot + RotateAround(displayed[k] - pivot, fwdAxis, cw, sw);
                        Joint kneeRot = pivot + RotateAround(displayed[k + 1] - pivot, fwdAxis, cw, sw);
                        displayed[k + 1] = Joint.Mix(displayed[k + 1], kneeRot, .45f);
                    }
                    // Bank head partially (+45%), leaving vestibular stabilization (-55%) to keep eyes level!
                    // Rotating headAxes around forward gaze (displayed[7]) preserves gaze ray direction 100%!
                    float headBank = totalRoll * .45f;
                    float hc = (float)Math.Cos(headBank), hs = (float)Math.Sin(headBank);
                    Joint h5 = displayed[5], h6 = displayed[6];
                    displayed[5] = h5 * hc + h6 * hs;
                    displayed[6] = h6 * hc - h5 * hs;

                    // Carry tail base with pelvis banking
                    float tc = (float)Math.Cos(totalRoll * .55f), ts = (float)Math.Sin(totalRoll * .55f);
                    for (int k = TailBase; k <= TailTip; k++)
                        displayed[k] = pivot + RotateAround(displayed[k] - pivot, fwdAxis, tc, ts);
                }

                // 4. Secondary ear follow-through bounce + acoustic cursor-alert swivel
                float eBounce = (float)earBouncePos * mask;
                if (Math.Abs(eBounce) > .001f) {
                    displayed[EarStart].X += eBounce;
                    displayed[EarStart + 1].X += eBounce;
                    displayed[EarStart].Y += Math.Max(0, eBounce) * .45f;
                    displayed[EarStart + 1].Y += Math.Max(0, eBounce) * .45f;
                }
                if (earFocusL > .002 || earFocusR > .002) {
                    displayed[EarStart].X -= (float)earFocusL * mask;
                    displayed[EarStart].Y -= (float)earFocusL * .35f * mask;
                    displayed[EarStart + 1].X -= (float)earFocusR * mask;
                    displayed[EarStart + 1].Y -= (float)earFocusR * .35f * mask;
                }
            }

            if (liveEye && allowBody) {
                ApplyControlPose(mask, ref expression);
                ApplyPettingAndMicroPose(mask, ref expression);
                ApplyMusicRhythmPose(mask, ref expression);
            }

            // 5. Traveling 3D S-wave tail + centrifugal tip-whip + hunter tip-flick + breed carriage & "?" hook!
            //    Smoothly crossfade into/out of the perched ledge tail so neither landing nor hop-down ever pops.
            if (winPerchStage == WindowPerchStage.Perched) {
                float pw = (float)Smooth(winTailBlend);
                if (1f - pw > .005f && excited == 0 && !iconDrag)
                    ApplyBioTail(mask * (1f - pw));
                if (pw > .005f)
                    ApplyWindowPerchTail(mask);
            } else if (excited == 0 && !iconDrag) {
                // HopDown starts from the visible tail, including its previous motion.
                float blend = winPerchStage == WindowPerchStage.HopDown ? (float)Smooth(winPerchAge / .30) : 1f;
                if (blend > .005f) ApplyBioTail(mask * blend);
            }
        }

        // Expressive petting reactions (blissful head-rub press & classic feline "elevator butt" rump lift),
        // natural high-frequency head shake ("甩头抖毛"), and subtle hunter jaw chatter ("ek-ek-ek").
        void ApplyPettingAndMicroPose(float mask, ref Joint expression)
        {
            // 1. Petting reactions (strictly zero foot-slide & rigid tail-base attachment!)
            if (petLevel > .005) {
                float pw = (float)Smooth(petLevel) * mask;
                float rumpW = (float)Smooth(petRumpMix) * pw;
                float headW = (1f - (float)Smooth(petRumpMix)) * pw;
                Joint rightAxis = new Joint((float)Math.Cos(yaw), 0f, -(float)Math.Sin(yaw));

                if (rumpW > .005f) {
                    // Classic feline "elevator butt": rump & hind haunches rise, chest dips lovingly!
                    float dyPelvis = 5.6f * rumpW;
                    float dyMid = 2.4f * rumpW;
                    float dyChest = -2.2f * rumpW;
                    displayed[0].Y += dyPelvis;
                    displayed[1].Y += dyMid;
                    displayed[2].Y += dyChest;
                    displayed[3].Y += -1.5f * rumpW;
                    displayed[4].Y += -1.0f * rumpW;
                    for (int n = 0; n < 4; n++) {
                        int k = 8 + n * 5;
                        float dy = n < 2 ? dyChest : dyPelvis;
                        displayed[k].Y += dy;
                        displayed[k + 1].Y += dy * (n < 2 ? .45f : .52f);
                    }
                    for (int k = TailBase; k <= TailTip; k++) displayed[k].Y += dyPelvis;
                    displayed[EarStart].Y += .16f * rumpW;
                    displayed[EarStart + 1].Y += .16f * rumpW;
                }

                if (headW > .005f) {
                    // Blissful head/chin rub: head presses warmly upward & rocks with the stroke
                    float sway = (float)Math.Sin(petSwayPhase) * 1.45f * headW;
                    Joint sh = rightAxis * sway;
                    displayed[3] += sh * .55f + new Joint(0, 1.3f * headW, 0);
                    displayed[4] += sh + new Joint(0, 2.3f * headW, 0);
                    float roll = (float)(Math.Sin(petSwayPhase) * .17 * headW);
                    float rc = (float)Math.Cos(roll), rs = (float)Math.Sin(roll);
                    Joint h5 = displayed[5], h6 = displayed[6];
                    displayed[5] = h5 * rc + h6 * rs;
                    displayed[6] = h6 * rc - h5 * rs;
                    // Relaxed blissful ears tilted softly outward & down
                    displayed[EarStart].Y += .25f * headW;
                    displayed[EarStart + 1].Y += .25f * headW;
                    displayed[EarStart].X += .13f * headW;
                    displayed[EarStart + 1].X += .13f * headW;
                }

                expression.X = Math.Max(expression.X, .84f * pw);
            }

            // 2. Natural feline head shake ("甩头抖毛"): 3.5 rapid alternating skull rolls + floppy ear lag
            if (headShakeAge >= 0 && headShakeAge < HeadShakeDuration) {
                double u = headShakeAge / HeadShakeDuration;
                double env = Math.Sin(Math.PI * u) * (1.0 - .35 * u);
                float roll = (float)(Math.Sin(u * Math.PI * 7.0) * .33 * env) * mask;
                float rc = (float)Math.Cos(roll), rs = (float)Math.Sin(roll);
                Joint h5 = displayed[5], h6 = displayed[6];
                displayed[5] = h5 * rc + h6 * rs;
                displayed[6] = h6 * rc - h5 * rs;
                // Lagging floppy ear flutter around fixed ear roots (preserves exact ear root/length!)
                float earFlop = (float)(Math.Sin(u * Math.PI * 7.0 - .75) * .34 * env * breed.EarLiveliness) * mask;
                displayed[EarStart].Y += Math.Abs(earFlop) * .75f + earFlop * .35f;
                displayed[EarStart + 1].Y += Math.Abs(earFlop) * .75f - earFlop * .35f;
                displayed[EarStart].X += Math.Abs(earFlop) * .35f;
                displayed[EarStart + 1].X += Math.Abs(earFlop) * .35f;
            }

            // 3. Subtle rapid jaw chatter ("ek-ek-ek") synced to hunter chatter sound!
            if (chatterAge >= 0 && chatterAge < .36 && Meow <= .05f) {
                double u = chatterAge / .36;
                double pulse = Math.Max(0, Math.Sin(u * Math.PI * 6.0));
                float mouth = (float)(.24 * pulse * (1.0 - .3 * u)) * mask;
                expression.Y = Math.Max(expression.Y, mouth);
            }
        }

        // Propagates an organic traveling S-wave from tail base to tip while strictly
        // preserving every bone segment's exact length.
        void ApplyBioTail(float mask)
        {
            BreedSpec b = breed;
            Joint spine = displayed[2] - displayed[0];
            Joint fwd = new Joint(spine.X, 0f, spine.Z).Unit;
            if (fwd.Length < .1f) fwd = new Joint((float)Math.Sin(yaw), 0f, (float)Math.Cos(yaw));
            Joint side = Joint.Cross(new Joint(0, 1, 0), spine).Unit;
            if (side.Length < .1f) side = new Joint((float)Math.Cos(yaw), 0f, -(float)Math.Sin(yaw));
            side.X += .55f * Math.Abs(side.Z);
            side.Y = .32f * Math.Abs(side.Z);

            // Base traveling S-wave amplitude (always subtly alive when liveEye active, amplified by mood/celebration/controls)
            double ctrlWave = liveEye && sliderDragging ? .34 * controlBlend
                : liveEye && activeControl == ControlKind.Input && typingEnergy > .05 ? .14 * typingEnergy * controlBlend : 0;
            double baseWave = liveEye
                ? (tailMoodAmp + ctrlWave + .085 * (1 - runWeight * .5) + .05 * breathLevel) * b.TailWaveAmp
                : 0;
            double whip = liveEye ? (tailLag * .55 + tailWhipPos) : 0;

            // Crisp feline hunter tip-flick (last 30% of tail flicks rapidly during focused watching or button stalking)
            double tipFlick = 0;
            if (liveEye && petLevel > .15 && petRumpMix > .2) {
                // Happy excited micro-quiver along the raised tail during rump-scratch "elevator butt"!
                tipFlick = Math.Sin(clock * 26.0) * .18 * Smooth(petLevel) * Smooth(petRumpMix);
            } else if (liveEye && activeControl == ControlKind.Button && controlBlend > .2) {
                tipFlick = Math.Sin(clock * 11.5) * .42 * controlBlend * b.TailWaveAmp;
            } else if (liveEye && bioTipAge >= 0) {
                double u = bioTipAge / .44;
                tipFlick = bioTipSign * Math.Sin(u * Math.PI * 2.0) * Math.Sin(u * Math.PI) * .48 * b.TailWaveAmp;
            }

            // Breed vertical carriage (e.g., Ragdoll fluffy plume, Calico cheerful upright) + friendly "?" tip hook.
            // Streamline naturally into a horizontal counterbalance rudder during a fast gallop!
            bool seatedOrCalm = !Living || activity == Activity.Sit || activity == Activity.Watch ||
                activity == Activity.Turn || activity == Activity.Ready || activity == Activity.RubIn ||
                activity == Activity.RubOut || activity == Activity.Flight || activity == Activity.BackOff;
            double calmMask = seatedOrCalm ? (1.0 - Smooth((runWeight - .15) / .55)) : 0;
            bool allowHook = liveEye || b.Key != "black";
            double linkBoost = liveEye && activeControl == ControlKind.Link ? controlBlend : 0;
            double btnDrop = liveEye && activeControl == ControlKind.Button ? controlBlend : 0;
            double petLift = liveEye ? Smooth(petLevel) * (.16 + .44 * Smooth(petRumpMix)) : 0;
            double liftAmt = calmMask * (b.TailLift + petLift + .18 * linkBoost - .14 * btnDrop +
                (liveEye ? iconCelebrate * .22 + Math.Max(0, MoodAffection - .6) * .20 : 0));
            double hookAmt = allowHook ? calmMask * ((b.TailHook + .30 * linkBoost) *
                (1 + (liveEye ? iconCelebrate * .65 + Math.Max(0, MoodAffection - .55) * .5 : 0))) : 0;

            if (Math.Abs(baseWave) < .002 && Math.Abs(whip) < .002 && Math.Abs(tipFlick) < .002 &&
                Math.Abs(liftAmt) < .002 && Math.Abs(hookAmt) < .002)
                return;

            Joint last = displayed[TailBase];
            for (int k = TailBase + 1; k <= TailTip; k++) {
                float t = (k - TailBase) / 12f;
                Joint raw = displayed[k] - last;
                float segLen = raw.Length;
                last = displayed[k];
                if (segLen < .001f) { displayed[k] = displayed[k - 1]; continue; }

                Joint dir = raw * (1f / segLen);

                // Traveling S-wave: base leads, mid-tail counter-curves, tip trails smoothly by ~185 degrees
                double sWave = Math.Sin(bioWavePhase - t * 3.25) * baseWave * t * (.42 + .58 * t);
                double musicTail = (liveEye && musicEnergy > .05)
                    ? Math.Sin(musicPhase - t * 1.4) * .30 * Smooth(musicEnergy) * t * (.45 + .55 * t)
                    : 0;
                double lateral = (sWave + musicTail + whip * t * t + tipFlick * t * t * t) * mask;

                // Vertical lift tapers smoothly toward tip, while top 35% curls into a soft "?" hook
                double vert = liftAmt * (1.0 - .62 * t) * mask;
                float hookT = t > .62f ? (t - .62f) / .38f : 0f;
                double hook = hookT > 0 ? hookAmt * hookT * Math.Sqrt(hookT) * mask : 0;

                Joint delta = side * (float)lateral + new Joint(0f, (float)vert, 0f);
                if (hook > .001) delta += fwd * (float)(hook * .85) - new Joint(0f, (float)(hook * .48), 0f);

                dir = (dir + delta).Unit;
                displayed[k] = displayed[k - 1] + dir * segLen;
            }
        }
    }
}
