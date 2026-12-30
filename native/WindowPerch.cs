using System;
using System.Drawing;

namespace CatCursorLite
{
    enum WindowPerchStage
    {
        None = 0,
        Approach = 1,
        HopUp = 2,
        Perched = 3,
        HopDown = 4
    }

    // Active-window top-border perching ("趴窗口上沿陪你工作"):
    // 1. Approach: real walking/trotting stride right up beneath the window border (never levitating 300px!).
    // 2. HopUp: crisp, short 0.34s parabolic hop onto the visible top edge using bone-safe rear-hemisphere tail slerp.
    // 3. Perched: clean front-facing seated ledge pose with paws aligned on top of the border, bright gaze,
    //    and a smooth 0->1 low-hip-rooted tail draping over the title bar (zero 1-frame pop, zero shoulder clipping).
    // 4. HopDown: smooth tail retract (1->0) + gentle hop-off back into normal pursuit.
    sealed partial class Motion
    {
        WindowEdgeInfo winEdge;
        WindowPerchStage winPerchStage;
        IntPtr winPerchHwnd;
        Rectangle winPerchRect;
        double winPerchRelX;
        double winPerchAge, winPerchDwell, winPerchCooldown, winPerchLostTime;
        double winTailBlend, winPerchPoseAge;
        double winHopStartX, winHopStartY, winHopGoalX, winHopGoalY, winHopStartYaw;
        readonly Joint[] winHopPose = new Joint[EarStart + 2];
        readonly Joint[] winPerchTailFrom = new Joint[EarStart + 2];
        readonly Joint[] winPerchTailTo = new Joint[EarStart + 2];
        float winHopOpen = 1;
        Joint winHopExpr;
        int winPerchSide = 1;

        public WindowPerchStage WinPerchStage { get { return winPerchStage; } }
        public bool WindowPerched { get { return winPerchStage != WindowPerchStage.None; } }
        public IntPtr WindowPerchHwnd { get { return winPerchHwnd; } }
        public float WindowTailBlend { get { return (float)winTailBlend; } }

        public void SetWindowEdge(WindowEdgeInfo info)
        {
            winEdge = info;
        }

        void ClearWindowPerch()
        {
            winPerchStage = WindowPerchStage.None;
            winPerchHwnd = IntPtr.Zero;
            winPerchRect = Rectangle.Empty;
            winPerchRelX = winPerchAge = winPerchDwell = winPerchCooldown = winPerchLostTime = 0;
            winTailBlend = winPerchPoseAge = 0;
            winPerchSide = 1;
        }

        void CancelWindowPerchImmediate()
        {
            if (winPerchStage == WindowPerchStage.None) return;
            ReleasePose();
            winPerchStage = WindowPerchStage.None;
            winPerchHwnd = IntPtr.Zero;
            winPerchAge = winPerchDwell = winPerchLostTime = winTailBlend = 0;
            winPerchCooldown = Math.Max(winPerchCooldown, 4.5);
            Lift = 0;
        }

        void ComputePerchSlot(Rectangle r, Rectangle bounds, double scale, double preferX, out double goalX, out double goalY)
        {
            double s = Math.Max(.5, scale);
            // Stay clear of both the left corner and the top-right minimize/maximize/close window buttons.
            double minX = Math.Max(bounds.Left + 44 * s, r.Left + 48 * s);
            double maxX = Math.Min(bounds.Right - 44 * s, r.Right - 118 * s);
            if (maxX < minX) {
                minX = Math.Max(bounds.Left + 44 * s, r.Left + 36 * s);
                maxX = Math.Min(bounds.Right - 44 * s, r.Right - 36 * s);
            }
            goalX = Bound(preferX, minX, Math.Max(minX, maxX));
            // Align planted front paws (which project ~7.5*s below motion.Y in "sit") cleanly on top of r.Top.
            goalY = Bound(r.Top - 4.5 * s, bounds.Top + 92 * s, bounds.Bottom - 26 * s);
        }

        void SampleCenteredSeat(double u)
        {
            int id = clips["sit"];
            Pose(clock / 4, phase, 0, 0, 0);
            Apply(id, u, 0, 1);
            // Center the skull forward so live gaze drives eye/neck tracking symmetrically without squint distortion.
            double center = -Math.Atan2(J[7].X, J[7].Z);
            for (int k = 5; k <= 7; k++) J[k] = Twist(J[k], center);
            Open = 1f;
            Expression = new Joint();
            LifeFx = new Joint();
        }

        void BeginWindowPerch(Point p, double scale, Rectangle bounds)
        {
            InterruptLife();
            ClearMomentum();
            ClearExcitement();
            Rectangle r = winEdge.Rect;
            double preferX = Math.Abs(p.Y - r.Top) <= 64 * scale
                ? (X <= p.X ? p.X - 58 * scale : p.X + 58 * scale)
                : X;
            double gx, gy;
            ComputePerchSlot(r, bounds, scale, preferX, out gx, out gy);
            winPerchHwnd = winEdge.Hwnd;
            winPerchRect = r;
            winPerchRelX = gx - r.Left;
            winHopGoalX = gx; winHopGoalY = gy;
            winPerchDwell = 0;
            winPerchLostTime = 0;
            winPerchPoseAge = 0;
            winTailBlend = 0;
            winPerchSide = (gx - r.Left) < r.Width * .5 ? 1 : -1;

            // If far from the launch point below the window edge, walk/trot there naturally first!
            double launchY = Math.Min(bounds.Bottom - 24 * scale, gy + 44 * scale);
            if (Length((X - gx) / scale, (Y - launchY) / scale) > 68) {
                winPerchStage = WindowPerchStage.Approach;
                winPerchAge = 0;
            } else {
                BeginWindowHopUp();
            }
        }

        void BeginWindowHopUp()
        {
            winHopStartX = X; winHopStartY = Y; winHopStartYaw = yaw;
            Array.Copy(J, winHopPose, J.Length);
            winHopOpen = Open;
            winHopExpr = Expression;
            winPerchStage = WindowPerchStage.HopUp;
            winPerchAge = 0;
            winTailBlend = 0;
        }

        void StartWindowHopDown(Point p, double scale, Rectangle bounds)
        {
            if (winPerchStage == WindowPerchStage.HopDown || winPerchStage == WindowPerchStage.None) return;
            winHopStartX = X; winHopStartY = Y; winHopStartYaw = yaw;
            // Capture the exact currently displayed pose (including tail) so HopDown has ZERO 1-frame snap!
            Joint dummyExpr;
            var disp = FacePose(out dummyExpr);
            Array.Copy(disp, winHopPose, J.Length);
            winHopOpen = Open;
            winHopExpr = Expression;
            double dx = p.X - X, dy = p.Y - Y;
            double d = Length(dx, dy);
            double shiftX = d > 1 ? Bound(dx / d * 36 * scale, -48 * scale, 48 * scale) : 0;
            double dropY = Math.Max(Y + 46 * scale, Math.Min(Y + 78 * scale, p.Y));
            winHopGoalX = Bound(X + shiftX, bounds.Left + 40 * scale, bounds.Right - 40 * scale);
            winHopGoalY = Bound(dropY, bounds.Top + 92 * scale, bounds.Bottom - 22 * scale);
            winPerchStage = WindowPerchStage.HopDown;
            winPerchAge = 0;
            winTailBlend = 0; // Captured inside winHopPose; smoothly blends out over HopDown!
            winPerchCooldown = 6.0;
        }

        // Advance active-window perching state machine. Returns true when this layer owns the frame.
        bool StepWindowPerch(Point p, double now, double dt, double scale, Rectangle bounds, bool onCat, double dx, double dy)
        {
            if (winPerchCooldown > 0) winPerchCooldown = Math.Max(0, winPerchCooldown - dt);

            bool hardBlock = InputHeld || Stunned || Pulling || edge != 0 || iconHold || iconDrag ||
                iconTumble > 0 || ToyActive || rolling > 0 || dodging > 0 || striking || taps.Count > 0 ||
                sliderDragging;
            if (hardBlock) {
                if (winPerchStage != WindowPerchStage.None) CancelWindowPerchImmediate();
                winPerchDwell = 0;
                winTailBlend = 0;
                return false;
            }

            // 1. Check whether to initiate perching onto the foreground window's top border.
            if (winPerchStage == WindowPerchStage.None) {
                winTailBlend = Math.Max(0, winTailBlend - dt / .14);
                if (!winEdge.Valid || winPerchCooldown > 0 || petActive || activeControl != ControlKind.None ||
                    (Living && activity != Activity.Sit && activity != Activity.Watch)) {
                    winPerchDwell = 0;
                    return false;
                }

                Rectangle r = winEdge.Rect;
                double s = Math.Max(.5, scale);
                double curSpd = Length(dx, dy) / Math.Max(.001, dt);
                bool nearTopBar = p.X >= r.Left + 24 * s && p.X <= r.Right - 24 * s &&
                    Math.Abs(p.Y - r.Top) <= 46 * s && curSpd < 95;
                bool idleInsideWin = quiet >= 3.0 && r.Contains(p) &&
                    Math.Abs(X - Bound(X, r.Left, r.Right)) < 260 * s &&
                    Math.Abs(Y - r.Top) < 380 * s &&
                    (Resting || activity == Activity.Sit);

                if (nearTopBar || idleInsideWin) {
                    winPerchDwell += dt;
                    double need = nearTopBar ? .52 : .40;
                    if (winPerchDwell >= need) {
                        BeginWindowPerch(p, scale, bounds);
                    }
                } else {
                    winPerchDwell = Math.Max(0, winPerchDwell - dt * 2.0);
                }
                if (winPerchStage == WindowPerchStage.None) return false;
            }

            double speedPx = Length(dx, dy) / Math.Max(.001, dt);

            // 2. Approach: real walking/trotting stride to right below the window top edge.
            if (winPerchStage == WindowPerchStage.Approach) {
                winPerchAge += dt;
                if (!winEdge.Valid || winEdge.Hwnd != winPerchHwnd || winPerchAge > 2.2) {
                    winPerchStage = WindowPerchStage.None;
                    winPerchHwnd = IntPtr.Zero;
                    winPerchCooldown = 3.0;
                    return false;
                }
                winPerchRect = winEdge.Rect;
                ComputePerchSlot(winPerchRect, bounds, scale, winPerchRect.Left + winPerchRelX, out winHopGoalX, out winHopGoalY);
                double launchX = winHopGoalX;
                double launchY = Math.Min(bounds.Bottom - 24 * scale, winHopGoalY + 44 * scale);
                double remX = (launchX - X) / scale, remY = (launchY - Y) / scale;
                double dist = Length(remX, remY);

                // Abort approach cleanly if cursor actively sweeps far away.
                if (speedPx > 340 && Length((p.X - X) / scale, (p.Y - Y) / scale) > 260 && !winPerchRect.Contains(p)) {
                    winPerchStage = WindowPerchStage.None;
                    winPerchHwnd = IntPtr.Zero;
                    winPerchCooldown = 4.0;
                    return false;
                }

                clock += dt;
                double stepDist = Math.Min(dist, Math.Max(145, dist * 3.8) * dt);
                double sx = dist > .5 ? remX / dist * stepDist : 0;
                double sy = dist > .5 ? remY / dist * stepDist : 0;
                X = Bound(X + sx * scale, bounds.Left + 40 * scale, bounds.Right - 40 * scale);
                Y = Bound(Y + sy * scale, bounds.Top + 92 * scale, bounds.Bottom - 22 * scale);
                if (dist > 8) heading = Bearing(remX, remY);
                else heading = 0;
                // Ease out of the seated tail as the pet turns toward the launch point.
                Array.Copy(J,TailBase,winPerchTailFrom,TailBase,TailTip-TailBase+1);
                AnimateStride(sx, sy, dt);
                BlendTailSegmentChain(J,winPerchTailFrom,J,(float)(1-Math.Exp(-dt/.038)));
                LookAt(p, dt, scale);
                SyncSmoothTail();
                UpdateLiveliness(p, now, dt, scale);

                if (dist <= 18) {
                    BeginWindowHopUp();
                }
                return true;
            }

            clock += dt;

            // 3. HopUp: crisp, short parabolic leap up onto the top border (zero tail-through-face clipping!).
            if (winPerchStage == WindowPerchStage.HopUp) {
                const double dur = .48;
                winPerchAge += dt;
                double u = Math.Min(1.0, winPerchAge / dur);
                float su = (float)Smooth(u);
                // Smoothly decay locomotion weights during the jump arc so touchdown ResetStride never snaps!
                double decay = Math.Exp(-dt / .055);
                moveWeight *= decay;
                runWeight *= decay;
                gaitSpeed *= decay;
                speed *= decay;
                if (winEdge.Valid && winEdge.Hwnd == winPerchHwnd) {
                    winPerchRect = winEdge.Rect;
                    ComputePerchSlot(winPerchRect, bounds, scale, winPerchRect.Left + winPerchRelX, out winHopGoalX, out winHopGoalY);
                }
                X = winHopStartX + (winHopGoalX - winHopStartX) * su;
                Y = winHopStartY + (winHopGoalY - winHopStartY) * su;
                Lift = (float)(22.0 * Math.Sin(Math.PI * u));
                double curYaw = winHopStartYaw + AngleDelta(0, winHopStartYaw) * su;
                yaw = heading = curYaw;

                SampleCenteredSeat(0);
                // Keep all joints in a clean shortest-arc yaw blend, and route the tail smoothly
                // around the rear/side without any hard jump or cheek clipping.
                double dFrom = AngleDelta(curYaw, winHopStartYaw);
                double dTo = AngleDelta(curYaw, 0);
                for (int k = 0; k < J.Length; k++) {
                    if (k >= TailBase && k <= TailTip) {
                        winPerchTailFrom[k] = Twist(winHopPose[k], dFrom);
                        winPerchTailTo[k] = Twist(J[k], dTo);
                    } else {
                        J[k] = k < EarStart
                            ? Joint.Mix(Twist(winHopPose[k], dFrom), Twist(J[k], dTo), su)
                            : Joint.Mix(winHopPose[k], J[k], su);
                    }
                }
                BlendTailSegmentChain(J, winPerchTailFrom, winPerchTailTo, su);
                // Smooth C1 repulsion keeps proximal tail out of the front chest/face during mid-air turns.
                float sidePush = winPerchSide * .48f;
                for (int k = TailBase + 1; k <= TailTip; k++) {
                    Joint seg = J[k] - J[k - 1];
                    float sl = seg.Length;
                    if (sl < .001f) continue;
                    Joint dir = seg * (1f / sl);
                    float tProx = k <= TailBase + 6 ? 1f - (k - TailBase - 1) / 6f : 0f;
                    float fwdPush = tProx * (float)Smooth((dir.Z - .08) / .55) * (float)Math.Sin(Math.PI * u);
                    if (fwdPush > .001f) {
                        dir = (dir + new Joint(sidePush * fwdPush, 0f, -.45f * fwdPush)).Unit;
                        J[k] = J[k - 1] + dir * sl;
                    }
                }
                // Gentle front-paw tuck during leap arc.
                float air = (float)Math.Sin(Math.PI * u);
                for (int n = 0; n < 4; n++) {
                    int k = 8 + n * 5;
                    J[k + 2].Y += air * 3.0f;
                    J[k + 3].Y += air * 4.0f;
                }
                Open = winHopOpen + (1f - winHopOpen) * su;
                Expression = Joint.Mix(winHopExpr, new Joint(), su);
                Attention = .65f + .25f * su;
                winTailBlend = 0; // Ramp dangling tail smoothly AFTER touchdown!
                LookAt(p, dt, scale);

                if (u >= 1.0) {
                    winPerchStage = WindowPerchStage.Perched;
                    winPerchAge = 0;
                    winPerchPoseAge = 0;
                    winPerchLostTime = 0;
                    Lift = 0;
                    settleVel -= 16.0 * breed.SettleWeight;
                    earBounceVel += 2.8 * breed.EarLiveliness;
                    Hold(p, scale);
                }
                SyncSmoothTail();
                UpdateLiveliness(p, now, dt, scale);
                return true;
            }

            // 4. Perched: cozy seated ledge pose locked at 60 FPS to the window edge + smooth dangling tail!
            if (winPerchStage == WindowPerchStage.Perched) {
                winPerchAge += dt;
                winPerchPoseAge += dt;
                // Smoothly unfurl tail over the window border across 0.42s after landing (zero 1-frame snap!).
                winTailBlend = Math.Min(1.0, winTailBlend + dt / .42);

                bool winOk = winEdge.Valid && winEdge.Hwnd == winPerchHwnd;
                if (winOk) {
                    double jumpDist = Length(winEdge.Rect.Left - winPerchRect.Left, winEdge.Rect.Top - winPerchRect.Top);
                    if (jumpDist > 75 * scale) {
                        winOk = false;
                    } else {
                        winPerchLostTime = 0;
                        winPerchRect = winEdge.Rect;
                        double gx, gy;
                        ComputePerchSlot(winPerchRect, bounds, scale, winPerchRect.Left + winPerchRelX, out gx, out gy);
                        X = gx; Y = gy;
                    }
                } else {
                    // Brief 0.06s focus-flicker tolerance so transient tooltips/popups don't cause choppy bails.
                    winPerchLostTime += dt;
                }

                if (CanPet) {
                    UpdatePetProbe(p, now, dt, scale, onCat, dx, dy);
                } else if (onCat && (dx != 0 || dy != 0)) {
                    StartWindowHopDown(p, scale, bounds);
                }

                bool farSweep = !petActive && winPerchAge > .45 && speedPx > 320 &&
                    Length((p.X - X) / scale, (p.Y - Y) / scale) > 250 && !winPerchRect.Contains(p);
                if (winPerchLostTime > .06 || (!winOk && winEdge.Valid && winEdge.Hwnd != winPerchHwnd) || farSweep) {
                    if (winPerchStage == WindowPerchStage.Perched)
                        StartWindowHopDown(p, scale, bounds);
                }

                if (winPerchStage == WindowPerchStage.Perched) {
                    int id = clips["sit"];
                    double u = (winPerchPoseAge / Math.Max(2.8, lengths[id])) % 1.0;
                    SampleCenteredSeat(u);
                    yaw = heading = 0;
                    Attention = .92f;
                    LookAt(p, dt, scale);
                    SyncSmoothTail();
                    UpdateLiveliness(p, now, dt, scale);
                    return true;
                }
            }

            // 5. HopDown: silky hop-off with exact captured-pose continuity (zero 1-frame snap!).
            {
                const double dur = .30;
                winPerchAge += dt;
                double u = Math.Min(1.0, winPerchAge / dur);
                float su = (float)Smooth(u);
                X = winHopStartX + (winHopGoalX - winHopStartX) * su;
                Y = winHopStartY + (winHopGoalY - winHopStartY) * su;
                Lift = (float)(15.0 * Math.Sin(Math.PI * u));
                double targetYaw = Bearing(p.X - X, p.Y - Y);
                double curYaw = winHopStartYaw + AngleDelta(targetYaw, winHopStartYaw) * su;
                yaw = heading = curYaw;
                Pose(clock / 4, phase, curYaw, 0, 0);
                double dFrom = AngleDelta(curYaw, winHopStartYaw);
                for (int k = 0; k < J.Length; k++) {
                    if (k >= TailBase && k <= TailTip) {
                        winPerchTailFrom[k] = Twist(winHopPose[k], dFrom);
                        winPerchTailTo[k] = J[k];
                    } else {
                        J[k] = k < EarStart
                            ? Joint.Mix(Twist(winHopPose[k], dFrom), J[k], su)
                            : Joint.Mix(winHopPose[k], J[k], su);
                    }
                }
                BlendTailSegmentChain(J, winPerchTailFrom, winPerchTailTo, su);
                Open = winHopOpen + (1f - winHopOpen) * su;
                Expression = Joint.Mix(winHopExpr, new Joint(), su);
                Attention = 1f;
                LookAt(p, dt, scale);
                if (u >= 1.0) {
                    winPerchStage = WindowPerchStage.None;
                    winPerchHwnd = IntPtr.Zero;
                    winTailBlend = 0;
                    Lift = 0;
                    settleVel -= 20.0 * breed.SettleWeight;
                    earBounceVel += 3.2 * breed.EarLiveliness;
                    Hold(p, scale);
                    ReleasePose();
                    tailReturn = .29;
                    rejoining = true;
                    dodgePointer = p;
                }
                SyncSmoothTail();
                UpdateLiveliness(p, now, dt, scale);
                return true;
            }
        }

        // Smoothly sweep the seated cat's tail LOW around the outside of its hip/hind paw and drape
        // the outer half naturally down over the window's top edge (never sprouting from shoulder height,
        // never popping in 1 frame, and strictly preserving every tail segment's exact 52/12 bone length!).
        void ApplyWindowPerchTail(float mask)
        {
            if (winPerchStage != WindowPerchStage.Perched || winTailBlend < .005) return;
            float pw = (float)Smooth(winTailBlend) * mask;
            if (pw <= .005f) return;

            double sway = Math.Sin(clock * 1.9) * .28 +
                (musicEnergy > .05 ? Math.Sin(musicPhase) * .38 * musicEnergy : 0);
            float sideSign = winPerchSide;
            Joint last = displayed[TailBase];
            for (int k = TailBase + 1; k <= TailTip; k++) {
                float t = (k - TailBase) / 12f;
                Joint raw = displayed[k] - last;
                float segLen = raw.Length;
                last = displayed[k];
                if (segLen < .001f) { displayed[k] = displayed[k - 1]; continue; }

                // Base curves LOW along the ledge outside the hind paw, then outer 60% hangs gracefully
                // downward (-Y_world) past the top border with a soft rhythmic pendulum sway!
                Joint targetDir;
                if (t < .42f) {
                    float a = t / .42f;
                    targetDir = new Joint(sideSign * (.96f - .28f * a), -.26f - .16f * a, .50f + .38f * a).Unit;
                } else {
                    float a = (t - .42f) / .58f;
                    float swingX = (float)(sway * (.30 + .70 * a));
                    targetDir = new Joint(sideSign * (.26f * (1f - a)) + swingX, -.86f - .24f * a, .40f * (1f - .55f * a)).Unit;
                }
                Joint rawUnit = raw * (1f / segLen);
                Joint dir = SlerpDirection(rawUnit, targetDir, pw * (.35f + .65f * t), Math.PI);
                displayed[k] = displayed[k - 1] + dir * segLen;
            }
        }
    }
}
