using System;
using System.Drawing;

namespace CatCursorLite
{
    // Plan A: "击掌换班" Dual-Pet High-Five Relay Handoff Animation.
    // Smoothly runs outgoing pet and incoming pet on the same transparent canvas using shared baked
    // motion tables (zero duplicate table memory). Supports all 14 breeds on both floor and window ledges.
    sealed partial class Motion
    {
        const double HandoffDuration = 2.50;

        Motion handoffPeer;
        bool handoffActive, handoffClapped, handoffOnLedge;
        double handoffAge, handoffOutStartYaw, handoffMeetGap;
        double handoffOutPhase, handoffInPhase;
        double handoffOutPrevX, handoffInPrevX;
        double handoffClapPose;
        int handoffDir = 1;

        public bool HandoffActive { get { return handoffActive; } }
        internal Motion HandoffPeer { get { return handoffPeer; } }
        internal float HandoffOutX, HandoffOutY, HandoffOutAlpha = 1f;
        internal float HandoffInX, HandoffInY, HandoffInAlpha = 1f;
        internal float HandoffClapFx, HandoffClapX, HandoffClapY, HandoffClapProgress;
        internal double HandoffProgress { get { return handoffActive ? Math.Min(1.0, handoffAge / HandoffDuration) : 0; } }

        public void CancelHandoff()
        {
            if (!handoffActive) return;
            handoffActive = false;
            handoffAge = 0;
            handoffClapped = false;
            handoffClapPose = 0;
            HandoffOutX = HandoffOutY = HandoffInX = HandoffInY = 0;
            HandoffOutAlpha = 0f;
            HandoffInAlpha = 1f;
            HandoffClapFx = 0f;
            HandoffClapProgress = 0f;
            if (handoffPeer != null) handoffPeer.handoffClapPose = 0;
        }

        public void BeginBreedHandoff(string targetKey, Rectangle bounds, double now)
        {
            string prevKey = (handoffActive && handoffAge < .92 && handoffPeer != null)
                ? handoffPeer.BreedKey
                : BreedKey;
            bool keepLedge = (winPerchStage == WindowPerchStage.Perched &&
                (winPerchAnchor == PerchAnchorKind.WindowTop || winPerchAnchor == PerchAnchorKind.TaskbarTop));
            double startYaw = yaw;
            SetBreed(targetKey);
            if (prevKey == BreedKey || Stunned) {
                CancelHandoff();
                return;
            }

            InterruptLife();
            ClearMomentum();
            ClearExcitement();
            ClearAllPetEffects();
            taps.Clear();
            striking = false;
            rolling = dodging = returning = tailReturn = 0;
            if (typingAvoiding) CancelTypingAvoid();
            if (iconHold || iconDrag) { iconHold = iconDrag = false; }

            if (handoffPeer == null) handoffPeer = new Motion(this);
            handoffPeer.Reset();
            handoffPeer.SetBreed(prevKey);
            handoffPeer.X = X;
            handoffPeer.Y = Y;
            if (keepLedge) handoffPeer.winPerchStage = WindowPerchStage.Perched;

            handoffDir = (bounds.Right - X) >= (X - bounds.Left) ? 1 : -1;
            double avgLen = (handoffPeer.Breed.BodyLength + breed.BodyLength) * .5;
            handoffMeetGap = ClampD(46.0 + 9.0 * (avgLen - 1.0), 40.0, 56.0);

            handoffActive = true;
            handoffAge = 0;
            handoffClapped = false;
            handoffOnLedge = keepLedge;
            handoffOutStartYaw = startYaw;
            handoffOutPhase = handoffInPhase = 0;
            handoffOutPrevX = 0;
            handoffInPrevX = handoffDir * 124.0;
            handoffClapPose = 0;
            handoffPeer.handoffClapPose = 0;

            HandoffOutX = 0;
            HandoffOutY = 0;
            HandoffOutAlpha = 1f;
            HandoffInX = (float)handoffInPrevX;
            HandoffInY = 0;
            HandoffInAlpha = 0f;
            HandoffClapFx = 0f;
            HandoffClapProgress = 0f;
            HandoffClapX = 0f;
            HandoffClapY = -24f;

            // Opening greeting trill & brief call bubble from outgoing pet (distinct from incoming "HI!")
            SoundTrillEvents++;
            handoffPeer.BubbleWord = "HEY!";
            handoffPeer.playBubbleAge = 0;
        }

        double HandoffStrideDist(Motion m, double run)
        {
            return m.breed.Kind == AnimalKind.Cat ? (40.0 + 60.0 * run) : m.AnimalStride(run);
        }

        void UpdateHandoffClapCenter()
        {
            Motion op = handoffPeer;
            int outLeg = Math.Sin(op.yaw) >= 0 ? 1 : 0;
            int inLeg = Math.Sin(yaw) >= 0 ? 1 : 0;
            Joint ex;
            var outDisp = op.FacePose(out ex);
            var inDisp = FacePose(out ex);
            Joint pOut = outDisp[11 + outLeg * 5];
            Joint pIn = inDisp[11 + inLeg * 5];
            float outX = HandoffOutX + pOut.X;
            float outY = HandoffOutY - op.Lift + (float)Project(pOut);
            float inX = HandoffInX + pIn.X;
            float inY = HandoffInY - Lift + (float)Project(pIn);
            HandoffClapX = (outX + inX) * .5f;
            HandoffClapY = (outY + inY) * .5f;
        }

        bool StepBreedHandoff(Point p, double now, double dt, double scale, Rectangle bounds)
        {
            if (!handoffActive || handoffPeer == null) return false;
            Motion op = handoffPeer;
            handoffAge += dt;
            clock += dt;
            op.clock += dt;
            quiet = 0;
            idleReset = true;

            double t = Math.Min(HandoffDuration, handoffAge);
            double dir = handoffDir;
            double gap = handoffMeetGap;
            double outMeetYaw = dir * 1.48;
            double inMeetYaw = -dir * 1.48;
            double outExitYaw = -dir * 1.48;

            // --- Outgoing Pet Choreography ---
            double outX, outY = 0, outYaw, outWalk, outRun = 0;
            float outAlpha = 1f;
            op.Lift = 0;
            if (t < .62) {
                double u = Smooth(t / .62);
                outX = -dir * gap * u;
                outYaw = handoffOutStartYaw + AngleDelta(outMeetYaw, handoffOutStartYaw) * u;
                outWalk = Math.Sin(Math.PI * (t / .62)) * .88;
                outRun = op.breed.Kind == AnimalKind.Rabbit ? .25 : op.breed.Kind == AnimalKind.Dog ? .18 : 0;
            } else if (t < 1.32) {
                outX = -dir * gap;
                outYaw = outMeetYaw;
                outWalk = 0;
            } else if (t < 2.02) {
                double u = (t - 1.32) / .70;
                double su = u * u * (1.6 - .6 * u);
                outX = -dir * (gap + (126.0 - gap) * su);
                outYaw = outMeetYaw + AngleDelta(outExitYaw, outMeetYaw) * Smooth((t - 1.32) / .24);
                outWalk = Math.Min(1.0, Smooth((t - 1.32) / .12));
                outRun = op.breed.Kind == AnimalKind.Cat ? .35 : op.breed.Kind == AnimalKind.Rabbit ? .55 : op.breed.Kind == AnimalKind.Dog ? .40 : .15;
                if (handoffOnLedge) {
                    outY = 26.0 * u * u;
                    op.Lift = (float)(20.0 * Math.Sin(Math.PI * u));
                }
                if (t > 1.68) outAlpha = (float)(1.0 - Smooth((t - 1.68) / .34));
            } else {
                outX = -dir * 126.0;
                outYaw = outExitYaw;
                outWalk = 0;
                outAlpha = 0f;
            }
            double outDx = Math.Abs(outX - handoffOutPrevX);
            handoffOutPrevX = outX;
            handoffOutPhase += outDx / Math.Max(12.0, HandoffStrideDist(op, outRun));
            HandoffOutX = (float)outX;
            HandoffOutY = (float)outY;
            HandoffOutAlpha = Math.Max(0f, Math.Min(1f, outAlpha));
            double clapEnv = Smooth((t - .62) / .24) * (1.0 - Smooth((t - 1.18) / .22));
            // Brief crisp recoil dip right at slap peak (~0.94s)
            double slapRecoil = 1.0 - .14 * Math.Exp(-Math.Pow((t - .96) / .06, 2));
            op.handoffClapPose = clapEnv * slapRecoil;
            op.yaw = op.heading = outYaw;
            op.Pose(op.clock / 4, handoffOutPhase, outYaw, (float)outWalk, (float)outRun);
            op.Open = 1f;
            op.Expression = new Joint();
            op.LifeFx = new Joint();
            op.Attention = 0f;
            if (op.breed.Kind == AnimalKind.Cat) op.SmoothStrideTail(dt);
            else op.SyncSmoothTail();
            op.UpdateLiveliness(p, now, dt, scale);

            // --- Incoming Pet Choreography ---
            double inX, inYaw, inWalk, inRun = 0;
            float inAlpha = 1f;
            double inEndYaw = handoffOnLedge ? 0.0 : ClampD(Bearing(p.X - X, p.Y - Y), -1.1, 1.1);
            Lift = 0;
            if (t < .68) {
                double u = t / .68;
                double su = 1.0 - Math.Pow(1.0 - u, 2.1);
                inX = dir * (124.0 - (124.0 - gap) * su);
                inYaw = inMeetYaw;
                inWalk = Math.Min(1.0, (1.0 - Smooth((t - .52) / .16)) * 1.0);
                inRun = breed.Kind == AnimalKind.Cat ? .35 : breed.Kind == AnimalKind.Rabbit ? .52 : breed.Kind == AnimalKind.Dog ? .40 : .15;
                inAlpha = (float)Smooth(t / .24);
            } else if (t < 1.32) {
                inX = dir * gap;
                inYaw = inMeetYaw;
                inWalk = 0;
            } else if (t < 2.06) {
                double u = Smooth((t - 1.32) / .74);
                inX = dir * gap * (1.0 - u);
                inYaw = inMeetYaw + AngleDelta(inEndYaw, inMeetYaw) * u;
                inWalk = Math.Sin(Math.PI * ((t - 1.32) / .74)) * .85;
                inRun = breed.Kind == AnimalKind.Rabbit ? .22 : breed.Kind == AnimalKind.Dog ? .16 : 0;
            } else {
                inX = 0;
                inYaw = inEndYaw;
                inWalk = 0;
            }
            double inDx = Math.Abs(inX - handoffInPrevX);
            handoffInPrevX = inX;
            handoffInPhase += inDx / Math.Max(12.0, HandoffStrideDist(this, inRun));
            HandoffInX = (float)inX;
            HandoffInY = 0f;
            HandoffInAlpha = Math.Max(0f, Math.Min(1f, inAlpha));
            handoffClapPose = clapEnv * slapRecoil;
            yaw = heading = inYaw;

            if (handoffOnLedge && t >= 1.96) {
                double sitBlend = Smooth((t - 1.96) / .54);
                SampleCenteredSeat((clock / Math.Max(2.8, ActionSeconds("sit"))) % 1.0, inEndYaw);
                Array.Copy(J, winPerchTailFrom, J.Length);
                Pose(clock / 4, handoffInPhase, inYaw, (float)inWalk, (float)inRun);
                for (int k = 0; k < J.Length; k++) {
                    if (k >= TailBase && k <= TailTip) continue;
                    J[k] = Joint.Mix(J[k], winPerchTailFrom[k], (float)sitBlend);
                }
                BlendTailSegmentChain(J, J, winPerchTailFrom, (float)sitBlend);
                winTailBlend = sitBlend * .5;
            } else {
                Pose(clock / 4, handoffInPhase, inYaw, (float)inWalk, (float)inRun);
            }
            Open = 1f;
            Expression = new Joint();
            LifeFx = new Joint();
            Attention = (float)Smooth((t - 1.32) / .74);

            if (t >= .92 && !handoffClapped) {
                handoffClapped = true;
                SoundSwatEvents++;
                SoundMeowEvents++;
                op.playBubbleAge = -1;
                op.playBubble = 0;
                BubbleWord = "HI!";
                playBubbleAge = 0;
                happyAge = 0;
                settleVel -= 10.0 * breed.SettleWeight;
                UpdateHandoffClapCenter();
            }
            HandoffClapFx = (float)(Smooth((t - .88) / .08) * (1.0 - Smooth((t - 1.06) / .42)));
            HandoffClapProgress = (float)ClampD((t - .88) / .60, 0.0, 1.0);

            if (Attention > .05f) LookAt(p, dt, scale);
            if (breed.Kind == AnimalKind.Cat) SmoothStrideTail(dt);
            else SyncSmoothTail();
            UpdateLiveliness(p, now, dt, scale);

            if (handoffAge >= HandoffDuration) {
                handoffActive = false;
                handoffClapPose = 0;
                op.handoffClapPose = 0;
                HandoffOutX = HandoffOutY = HandoffInX = HandoffInY = 0;
                HandoffOutAlpha = 0f;
                HandoffInAlpha = 1f;
                HandoffClapFx = 0f;
                HandoffClapProgress = 0f;
                if (handoffOnLedge) {
                    winPerchPoseAge = 0;
                    winPerchQuiet = 0;
                } else {
                    Hold(p, scale);
                }
            }
            return true;
        }

        // Presentation-only high-five front-paw raise (zero tail-bone or ear distortion!).
        void ApplyHandoffPose(float mask, ref Joint expression)
        {
            if (handoffClapPose <= .005) return;
            float cp = (float)handoffClapPose * mask;
            if (cp <= .005f) return;

            int pawLeg = Math.Sin(yaw) >= 0 ? 1 : 0;
            float reachSign = Math.Sin(yaw) >= 0 ? 1f : -1f;
            int k = 8 + pawLeg * 5;
            Joint reach = new Joint(reachSign * 18f * cp, 22f * cp, 2f * cp);
            displayed[k + 1] += reach * .45f;
            displayed[k + 2] += reach * .86f;
            displayed[k + 3] += reach;

            // Proud joyful chest/head lift & perked ears while high-fiving!
            displayed[2].Y += 1.2f * cp;
            displayed[3].Y += 1.8f * cp;
            displayed[4].Y += 2.4f * cp;
            displayed[EarStart].X -= .12f * cp;
            displayed[EarStart + 1].X -= .12f * cp;
            expression.X = Math.Max(expression.X, .76f * cp);
        }
    }
}
