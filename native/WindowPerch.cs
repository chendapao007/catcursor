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
        HopDown = 4,
        CrossHop = 5
    }

    // Complete window-companion choreography:
    // 1. Caption Drag Ride: dragging the perched window's title bar keeps the cat locked on the border
    //    at 60 Hz with crouched bracing, airplane ears, inertial tail whip, and landing settle.
    // 2. Interior Work-Area Clicks: clicking deep inside the active window triggers a curious forward-down
    //    peek + ear twitch instead of scaring the cat off the ledge.
    // 3. Maximized Window Fallbacks: automatically perches on top of the bottom taskbar (TaskbarTop) or
    //    peeks inward from the left/right monitor frame (EdgePeek) when the active window is maximized.
    // 4. Cross-Window Parabolic Hop: switching to a neighboring eligible window launches directly from
    //    Window A's top border onto Window B's top border without dropping to the floor.
    // 5. Ledge Sidestep Yielding & Poses: sidesteps smoothly along the border when the cursor approaches
    //    tabs/buttons, patrols occasionally, and shifts naturally among Observe / Curious Peek / Cozy Nap.
    // 6. Fullscreen Quiet Mode: detects borderless/exclusive fullscreen video/PPT/games and politely walks
    //    out of the center & subtitle zone into a quiet corner without triggering unsolicited idle antics.
    sealed partial class Motion
    {
        WindowEdgeInfo winEdge;
        WindowPerchStage winPerchStage;
        PerchAnchorKind winPerchAnchor;
        IntPtr winPerchHwnd;
        Rectangle winPerchRect;
        double winPerchRelX, winSlideGoalRelX;
        double winPerchAge, winPerchDwell, winPerchCooldown, winPerchLostTime, winFarSweepTime;
        double winTailBlend, winPerchPoseAge, winPerchQuiet, winPatrolTimer;
        double winHopStartX, winHopStartY, winHopGoalX, winHopGoalY, winHopStartYaw;
        double winCrossHopDur = .62, winCrossHopPeak = 44, winCrossJumpYaw;
        bool winCrossLanded;
        double winRideVelX, winRideVelY, winRideBrace, winRideTailLag;
        double winClickPeekAge = -1, winPeekWeight, winNapWeight;
        double winScrollAge = -1, winScrollStrength;
        int winScrollDir;
        double winSidestepPhase, winSidestepBlend;
        double winSidestepVel, winSidestepYaw, winSidestepWalk, winSidestepGoalCooldown;
        int winSidestepDir;
        double fsStillTime, fsGoalX, fsGoalY;
        Point winClickPeekTarget;
        readonly Joint[] winHopPose = new Joint[EarStart + 2];
        readonly Joint[] winJumpCrouch = new Joint[EarStart + 2];
        readonly Joint[] winJumpPrevTail = new Joint[EarStart + 2];
        readonly Joint[] winPerchTailFrom = new Joint[EarStart + 2];
        readonly Joint[] winPerchTailTo = new Joint[EarStart + 2];
        float winHopOpen = 1;
        Joint winHopExpr;
        int winPerchSide = 1, winPerchEdgeSide = 1;
        bool winCaptionRide, winInteriorHold, winSidestepping;
        bool fullscreenQuiet, fsRetreating;

        public WindowPerchStage WinPerchStage { get { return winPerchStage; } }
        public PerchAnchorKind WinPerchAnchor { get { return winPerchAnchor; } }
        public Rectangle WinPerchRect { get { return winPerchRect; } }
        public int WinPerchEdgeSide { get { return winPerchEdgeSide; } }
        public bool WindowPerched { get { return winPerchStage != WindowPerchStage.None; } }
        public IntPtr WindowPerchHwnd { get { return winPerchHwnd; } }
        public float WindowTailBlend { get { return (float)winTailBlend; } }
        public bool WinCaptionRiding { get { return winCaptionRide; } }
        public float WinRideBrace { get { return (float)winRideBrace; } }
        public bool WinClickPeeking { get { return winPeekWeight > .12; } }
        internal float WinScrollStrength { get { return (float)winScrollStrength; } }
        public float WinNapWeight { get { return (float)winNapWeight; } }
        public bool WinSidestepping { get { return winSidestepping; } }
        internal double WinSidestepYaw { get { return winSidestepYaw; } }
        internal double WinSidestepWalk { get { return winSidestepWalk; } }
        public bool FullscreenQuiet { get { return fullscreenQuiet; } }

        public void SetWindowEdge(WindowEdgeInfo info)
        {
            winEdge = info;
            fullscreenQuiet = info.FullscreenApp;
        }

        void ResetWindowSidestep()
        {
            winSidestepPhase = winSidestepBlend = 0;
            winSidestepVel = winSidestepYaw = winSidestepWalk = winSidestepGoalCooldown = 0;
            winSidestepDir = 0;
            winSidestepping = false;
        }

        void ClearWindowPerch()
        {
            winPerchStage = WindowPerchStage.None;
            winPerchAnchor = PerchAnchorKind.WindowTop;
            winPerchHwnd = IntPtr.Zero;
            winPerchRect = Rectangle.Empty;
            winPerchRelX = winSlideGoalRelX = 0;
            winPerchAge = winPerchDwell = winPerchCooldown = winPerchLostTime = winFarSweepTime = 0;
            winTailBlend = winPerchPoseAge = winPerchQuiet = 0;
            winPatrolTimer = 18.0;
            winRideVelX = winRideVelY = winRideBrace = winRideTailLag = 0;
            winClickPeekAge = -1; winPeekWeight = winNapWeight = 0;
            winScrollAge = -1; winScrollStrength = 0; winScrollDir = 0;
            ResetWindowSidestep();
            winPerchSide = winPerchEdgeSide = 1;
            winCrossJumpYaw = 0;
            winCrossLanded = false;
            winCaptionRide = winInteriorHold = false;
            fullscreenQuiet = fsRetreating = false;
            fsStillTime = 0;
        }

        void CancelWindowPerchImmediate()
        {
            if (winPerchStage == WindowPerchStage.None) return;
            ReleasePose();
            winPerchStage = WindowPerchStage.None;
            winPerchHwnd = IntPtr.Zero;
            winPerchAge = winPerchDwell = winPerchLostTime = winFarSweepTime = winTailBlend = 0;
            winRideVelX = winRideVelY = winRideBrace = winRideTailLag = 0;
            winClickPeekAge = -1; winPeekWeight = winNapWeight = 0;
            winScrollAge = -1; winScrollStrength = 0; winScrollDir = 0;
            ResetWindowSidestep();
            winCaptionRide = winInteriorHold = false;
            winPerchCooldown = Math.Max(winPerchCooldown, 4.5);
            Lift = 0;
        }

        void GetAnchorSpan(PerchAnchorKind kind, Rectangle r, Rectangle bounds, double scale, out double minX, out double maxX)
        {
            double s = Math.Max(.5, scale);
            if (kind == PerchAnchorKind.TaskbarTop) {
                minX = Math.Max(bounds.Left + 48 * s, r.Left + 115 * s);
                maxX = Math.Min(bounds.Right - 48 * s, r.Right - 220 * s);
                if (maxX < minX) {
                    minX = Math.Max(bounds.Left + 44 * s, r.Left + 44 * s);
                    maxX = Math.Min(bounds.Right - 44 * s, r.Right - 44 * s);
                }
                return;
            }
            // WindowTop: stay clear of both the left corner and top-right window caption buttons.
            minX = Math.Max(bounds.Left + 44 * s, r.Left + 48 * s);
            maxX = Math.Min(bounds.Right - 44 * s, r.Right - 118 * s);
            if (maxX < minX) {
                minX = Math.Max(bounds.Left + 44 * s, r.Left + 36 * s);
                maxX = Math.Min(bounds.Right - 44 * s, r.Right - 36 * s);
            }
        }

        void ComputePerchSlotForAnchor(PerchAnchorKind kind, int edgeSide, Rectangle r, Rectangle bounds,
            double scale, double preferX, double preferY, out double goalX, out double goalY)
        {
            double s = Math.Max(.5, scale);
            if (kind == PerchAnchorKind.EdgePeek) {
                int side = edgeSide < 0 ? -1 : 1;
                goalX = side < 0 ? bounds.Left + 34 * s : bounds.Right - 34 * s;
                double minY = bounds.Top + 125 * s;
                double maxY = Math.Max(minY, Math.Min(bounds.Bottom - 45 * s, r.Bottom - 42 * s));
                goalY = Bound(preferY, minY, maxY);
                return;
            }
            double minX, maxX;
            GetAnchorSpan(kind, r, bounds, scale, out minX, out maxX);
            goalX = Bound(preferX, minX, Math.Max(minX, maxX));
            double maxFloor = kind == PerchAnchorKind.TaskbarTop ? bounds.Bottom - 16 * s : bounds.Bottom - 26 * s;
            // Align planted front paws (which project ~7.5*s below motion.Y in "sit") cleanly on top of r.Top.
            goalY = Bound(r.Top - 4.5 * s, bounds.Top + 92 * s, maxFloor);
        }

        // Check whether a click lands calmly inside the watched work area (far enough from the cat
        // that it should trigger a curious downward peek instead of scaring the cat off the ledge).
        bool IsPerchInteriorClick(Point at)
        {
            if (winPerchStage != WindowPerchStage.Perched) return false;
            double s = Math.Max(.5, lastScale);
            if (Length((at.X - X) / s, (at.Y - Y) / s) <= 115) return false;
            if (winPerchAnchor == PerchAnchorKind.WindowTop)
                return winPerchRect.Contains(at) && at.Y > winPerchRect.Top + 34 * s;
            if (winPerchAnchor == PerchAnchorKind.TaskbarTop)
                return at.Y < winPerchRect.Top - 20 * s;
            if (winPerchAnchor == PerchAnchorKind.EdgePeek)
                return winPerchRect.Contains(at);
            return false;
        }

        void TriggerPerchPeek(Point at)
        {
            winClickPeekTarget = at;
            winClickPeekAge = 0;
            winPerchQuiet = 0;
            if (winNapWeight > .15) {
                earTwitchAge = 0;
                earTwitchSide = random.Next(2);
            }
        }

        bool IsPerchInteriorScroll(Point at)
        {
            double s = Math.Max(.5, lastScale);
            if (Length((at.X - X) / s, (at.Y - Y) / s) <= 95) return false;
            if (winPerchAnchor == PerchAnchorKind.WindowTop)
                return winPerchRect.Contains(at);
            if (winPerchAnchor == PerchAnchorKind.TaskbarTop)
                return at.Y < winPerchRect.Top - 14 * s;
            if (winPerchAnchor == PerchAnchorKind.EdgePeek)
                return winPerchRect.Contains(at);
            return false;
        }

        // Scrolling inside the watched window keeps the cat perched with a gentle reading-follow
        // nod and tail twitch; scrolling near/on the cat or outside the window still triggers a roll.
        bool HandlePerchScroll(int delta, Point at)
        {
            if (Stunned || edge != 0 || iconHold || iconDrag || iconTumble > 0 || dodging > 0) return false;
            double s = Math.Max(.5, lastScale);
            if (winPerchStage == WindowPerchStage.Perched) {
                if (IsPerchInteriorScroll(at)) {
                    winScrollDir = Math.Sign(delta);
                    winScrollAge = 0;
                    winScrollStrength = Math.Min(1.0, winScrollStrength * .45 + .72);
                    winFarSweepTime = 0;
                    if (winNapWeight > .15) {
                        winPerchQuiet = Math.Min(winPerchQuiet, 8.0);
                        earTwitchAge = 0;
                        earTwitchSide = random.Next(2);
                    } else {
                        winPerchQuiet = Math.Min(winPerchQuiet, 12.0);
                    }
                    return true;
                }
            } else if (winPerchStage == WindowPerchStage.Approach ||
                       winPerchStage == WindowPerchStage.HopUp ||
                       winPerchStage == WindowPerchStage.CrossHop) {
                if (IsPerchInteriorScroll(at)) return true;
            }
            CancelWindowPerchImmediate();
            return false;
        }

        // Handle clicks while perched:
        // - #1 Left-press on perched window caption -> hold perch & ride the dragged window!
        // - #4 Left-press on a neighboring eligible floating window B -> immediately launch CrossHop A -> B!
        // - #2 Click inside work area (away from cat) -> stay perched & peek curiously down!
        // - Click near cat, outside non-window area, border resize, or icon grab -> cancel perch immediately.
        bool HandlePerchPress(string button, Point at, int resize, bool iconHit, bool onWindowCaption, WindowEdgeInfo neighborWindow)
        {
            if (!WindowPerched) return false;
            if (resize != 0 || iconHit) {
                CancelWindowPerchImmediate();
                return false;
            }
            if (winPerchStage == WindowPerchStage.Perched) {
                if (button == "L" && onWindowCaption && winPerchAnchor == PerchAnchorKind.WindowTop) {
                    winCaptionRide = true;
                    winInteriorHold = false;
                    winPerchQuiet = 0;
                    winFarSweepTime = 0;
                    return true;
                }
                if (button == "L" && neighborWindow.Valid && neighborWindow.AnchorKind == PerchAnchorKind.WindowTop &&
                    neighborWindow.Hwnd != winPerchHwnd && winPerchAnchor == PerchAnchorKind.WindowTop) {
                    double s = Math.Max(.5, lastScale);
                    Rectangle bounds = lastStepBounds.Width > 0 ? lastStepBounds : new Rectangle(0, 0, 2560, 1440);
                    double nx, ny;
                    ComputePerchSlotForAnchor(PerchAnchorKind.WindowTop, 1, neighborWindow.Rect, bounds, s,
                        at.X, neighborWindow.Rect.Top, out nx, out ny);
                    double hopDist = Length((nx - X) / s, (ny - Y) / s);
                    if (hopDist >= 20 && hopDist <= 960) {
                        BeginCrossWindowHop(neighborWindow, nx, ny, s);
                        return true;
                    }
                }
                if ((button == "L" || button == "R") && IsPerchInteriorClick(at)) {
                    if (button == "L") winInteriorHold = true;
                    winFarSweepTime = 0;
                    TriggerPerchPeek(at);
                    return true;
                }
            }
            CancelWindowPerchImmediate();
            return false;
        }

        void ReleasePerchHold()
        {
            if (winCaptionRide && winRideBrace > .18) {
                settleVel -= 12.0 * winRideBrace * breed.SettleWeight;
                earBounceVel += 2.2 * breed.EarLiveliness;
            }
            winCaptionRide = false;
            winInteriorHold = false;
        }

        void SampleCenteredSeat(double u, double yawAngle = 0)
        {
            if(breed.Kind==AnimalKind.Cat) {
                Pose(clock / 4, phase, yawAngle, 0, 0);
                Apply(clips["sit"], u, yawAngle, 1);
            } else {
                Pose(clock / 4, phase, 0, 0, 0);
                AnimalSeat(u);
                for(int k=0;k<EarStart;k++) J[k]=Twist(J[k],yawAngle);
            }
            // Center the skull along yawAngle so live gaze drives eye/neck tracking symmetrically.
            double center = AngleDelta(yawAngle, Math.Atan2(J[7].X, J[7].Z));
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
            winPerchAnchor = winEdge.AnchorKind;
            winPerchEdgeSide = winEdge.EdgeSide == 0 ? 1 : winEdge.EdgeSide;
            Rectangle r = winEdge.Rect;
            double preferX = winPerchAnchor == PerchAnchorKind.WindowTop && Math.Abs(p.Y - r.Top) <= 64 * scale
                ? (X <= p.X ? p.X - 58 * scale : p.X + 58 * scale)
                : X;
            double preferY = winPerchAnchor == PerchAnchorKind.EdgePeek ? p.Y : Y;
            double gx, gy;
            ComputePerchSlotForAnchor(winPerchAnchor, winPerchEdgeSide, r, bounds, scale, preferX, preferY, out gx, out gy);
            winPerchHwnd = winEdge.Hwnd;
            winPerchRect = r;
            winPerchRelX = winSlideGoalRelX = gx - r.Left;
            winHopGoalX = gx; winHopGoalY = gy;
            winPerchDwell = 0;
            winPerchLostTime = 0;
            winFarSweepTime = 0;
            winPerchPoseAge = 0;
            winPerchQuiet = 0;
            winPatrolTimer = 16.0 + random.NextDouble() * 8.0;
            winTailBlend = 0;
            winRideVelX = winRideVelY = winRideBrace = winRideTailLag = 0;
            winClickPeekAge = -1; winPeekWeight = winNapWeight = 0;
            winScrollAge = -1; winScrollStrength = 0; winScrollDir = 0;
            ResetWindowSidestep();
            winCaptionRide = winInteriorHold = false;
            winPerchSide = winPerchAnchor == PerchAnchorKind.EdgePeek
                ? -winPerchEdgeSide
                : ((gx - r.Left) < r.Width * .5 ? 1 : -1);

            if (winPerchAnchor == PerchAnchorKind.EdgePeek) {
                if (Length((X - gx) / scale, (Y - gy) / scale) > 36) {
                    winPerchStage = WindowPerchStage.Approach;
                    winPerchAge = 0;
                } else {
                    BeginWindowHopUp();
                }
                return;
            }

            // If far from the launch point adjacent to the ledge, walk/trot there naturally first!
            double launchY = winPerchAnchor == PerchAnchorKind.TaskbarTop
                ? Math.Max(bounds.Top + 92 * scale, gy - 44 * scale)
                : Math.Min(bounds.Bottom - 24 * scale, gy + 44 * scale);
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
            Joint dummyExpr;
            var disp = FacePose(out dummyExpr);
            Array.Copy(disp, winHopPose, J.Length);
            Array.Copy(winHopPose, J, J.Length);
            Array.Copy(winHopPose, winJumpCrouch, J.Length);
            Array.Copy(winHopPose, winJumpPrevTail, J.Length);
            winHopOpen = Open;
            winHopExpr = Expression;
            winCrossJumpYaw = winPerchAnchor == PerchAnchorKind.EdgePeek
                ? -winPerchEdgeSide * .72
                : Bound(Math.Atan2(winHopGoalX - winHopStartX, 90.0 * Math.Max(.5, lastScale)), -.65, .65);
            winCrossLanded = false;
            winPerchStage = WindowPerchStage.HopUp;
            winPerchAge = 0;
            winTailBlend = 0;
        }

        // #4: Launch directly from Window A's top border onto neighboring Window B's top border
        //     with a full 5-phase feline leap (aim/crouch -> hind push-off -> stretched bound -> catch -> sit).
        void BeginCrossWindowHop(WindowEdgeInfo nextEdge, double goalX, double goalY, double scale)
        {
            double s = Math.Max(.5, scale);
            winHopStartX = X; winHopStartY = Y; winHopStartYaw = yaw;
            Joint dummyExpr;
            var disp = FacePose(out dummyExpr);
            Array.Copy(disp, winHopPose, J.Length);
            Array.Copy(winHopPose, J, J.Length);
            Array.Copy(winHopPose, winJumpCrouch, J.Length);
            Array.Copy(winHopPose, winJumpPrevTail, J.Length);
            winHopOpen = Open;
            winHopExpr = Expression;

            winPerchAnchor = PerchAnchorKind.WindowTop;
            winPerchHwnd = nextEdge.Hwnd;
            winPerchRect = nextEdge.Rect;
            winPerchRelX = winSlideGoalRelX = goalX - nextEdge.Rect.Left;
            winPerchSide = winPerchRelX < nextEdge.Rect.Width * .5 ? 1 : -1;
            winHopGoalX = goalX; winHopGoalY = goalY;

            double dist = Length((goalX - X) / s, (goalY - Y) / s);
            winCrossHopDur = Bound(.56 + dist / 1150.0, .56, .92);
            double rawPeak = 34.0 + Math.Min(20.0, dist * .045);
            Rectangle bnd = lastStepBounds.Width > 0 ? lastStepBounds : new Rectangle(0, 0, 2560, 1440);
            double headRoom = Math.Max(26.0, (Math.Min(winHopStartY, goalY) - bnd.Top) / s - 78.0);
            winCrossHopPeak = Math.Min(rawPeak, Math.Max(28.0, headRoom));
            winCrossJumpYaw = dist > 8.0 ? Bearing(goalX - winHopStartX, goalY - winHopStartY) : 0;
            winCrossLanded = false;

            winPerchStage = WindowPerchStage.CrossHop;
            winPerchAge = 0;
            winPerchLostTime = 0;
            winFarSweepTime = 0;
            winPerchQuiet = 0;
            winTailBlend = 0;
            winRideVelX = winRideVelY = winRideBrace = winRideTailLag = 0;
            winClickPeekAge = -1; winPeekWeight = winNapWeight = 0;
            winScrollAge = -1; winScrollStrength = 0; winScrollDir = 0;
            ResetWindowSidestep();
            winCaptionRide = winInteriorHold = false;
        }

        // Athletic pre-jump feline crouch coiled strictly above planted paws.
        // Keep the tail attached while the hips turn. Limit angular velocity per
        // segment during takeoff, then let the landing blend finish the turn.
        void TrackJumpTail(double dt)
        {
            Joint old=J[TailBase];
            for(int k=TailBase+1;k<=TailTip;k++) {
                Joint next=J[k], target=next-old;
                Joint prior=winJumpPrevTail[k]-winJumpPrevTail[k-1];
                if(prior.Length>.001f && target.Length>.001f)
                    J[k]=J[k-1]+SlerpDirection(prior.Unit,target.Unit,1,6.5*dt)*target.Length;
                old=next;
            }
            Array.Copy(J,TailBase,winJumpPrevTail,TailBase,TailTip-TailBase+1);
        }

        void BuildFelineCrouchPose(double yawAngle, float crouch)
        {
            if(breed.Kind!=AnimalKind.Cat) { AnimalWindowJump(yawAngle,crouch,0); return; }
            Pose(clock / 4, 0, yawAngle, 0, 0);
            Joint fwd = new Joint((float)Math.Sin(yawAngle), 0f, (float)Math.Cos(yawAngle));
            float dyPelv = -4.5f * crouch, dyMid = -5.0f * crouch, dyChest = -8.5f * crouch;
            float dyNeck = -9.5f * crouch, dyHead = -11.0f * crouch;
            J[0] += new Joint(0, dyPelv, 0) - fwd * (4.0f * crouch);
            J[1] += new Joint(0, dyMid, 0) - fwd * (2.5f * crouch);
            J[2] += new Joint(0, dyChest, 0) - fwd * (2.5f * crouch);
            J[3] += new Joint(0, dyNeck, 0) + fwd * (1.5f * crouch);
            J[4] += new Joint(0, dyHead, 0) + fwd * (3.5f * crouch);
            for (int n = 0; n < 4; n++) {
                int k = 8 + n * 5;
                float dy = n < 2 ? dyChest : dyPelv;
                Joint shift = fwd * ((n < 2 ? -2.0f : -3.2f) * crouch);
                J[k] += new Joint(0, dy, 0) + shift;
                J[k + 1] += new Joint(0, dy * .48f, 0) + shift * .45f;
            }
            J[EarStart].X -= .24f * crouch;
            J[EarStart + 1].X -= .24f * crouch;
            // Anchor tail rigidly at rump and trail it low behind the coiled body (exact 52/12 bone lengths).
            float segLen = 52f / 12f;
            for (int k = TailBase + 1; k <= TailTip; k++) {
                float t = (k - TailBase) / 12f;
                float sway = (float)Math.Sin(clock * 11.0 - t * 2.2) * .16f * t;
                Joint side = new Joint((float)Math.Cos(yawAngle), 0f, -(float)Math.Sin(yawAngle));
                Joint dir = (fwd * (-1.0f) + side * sway + new Joint(0, -.15f + .55f * t * crouch, 0)).Unit;
                J[k] = J[k - 1] + dir * segLen;
            }
            Open = 1f;
            Expression = new Joint();
        }

        // Athletic airborne feline leap (push-off -> stretched supercat crest -> forepaw landing reach)
        // with rigid Rodrigues ballistic pitch and aerodynamic rudder tail (100% invariant bone lengths).
        void BuildFelineAirborneLeapPose(double yawAngle, double airU)
        {
            if(breed.Kind!=AnimalKind.Cat) { AnimalWindowJump(yawAngle,0,airU); return; }
            double u = Bound(airU, 0, 1);
            double runPhase = .18 + .40 * u;
            Pose(clock / 4, runPhase, yawAngle, 1f, 1f);

            float cy = (float)Math.Cos(yawAngle), sy = (float)Math.Sin(yawAngle);
            Joint fwd = new Joint(sy, 0f, cy);
            Joint latAxis = new Joint(cy, 0f, -sy);
            Joint up = new Joint(0f, 1f, 0f);

            float push = (float)(Smooth(u / .18) * (1.0 - Smooth((u - .20) / .24)));
            float crest = (float)(4.0 * u * (1.0 - u));
            float reach = (float)Smooth((u - .55) / .28);

            // Spine lengthens dynamically through the high bound crest.
            J[0] -= fwd * (3.0f * crest);
            J[2] += fwd * (4.0f * crest);
            J[3] += fwd * (4.0f * crest);
            J[4] += fwd * (4.2f * crest);

            Joint frontOff = fwd * (7.0f * push + 8.5f * crest + 6.0f * reach)
                + up * (5.0f * push + 2.5f * crest - 6.5f * reach);
            Joint hindOff = fwd * (-10.0f * push - 9.5f * crest + 8.5f * reach)
                + up * (-2.5f * push + 2.5f * crest + 3.0f * reach);

            for (int n = 0; n < 4; n++) {
                int k = 8 + n * 5;
                Joint off = n < 2 ? frontOff : hindOff;
                J[k + 1] += off * .55f;
                J[k + 2] += off;
                J[k + 3] += off;
            }
            J[EarStart].X += .13f * crest - .18f * reach;
            J[EarStart + 1].X += .13f * crest - .18f * reach;

            // Ballistic Rodrigues pitch: nose-up on ascent, level at crest, nose-down aiming at rim on descent.
            double pitch = (-.38 * (1.0 - u) + .34 * u) * Smooth(u / .12) * Smooth((1.0 - u) / .10);
            if (Math.Abs(pitch) > .001) {
                Joint pivot = (J[0] + J[2]) * .5f;
                float pc = (float)Math.Cos(pitch), ps = (float)Math.Sin(pitch);
                for (int k = 0; k < EarStart; k++) {
                    if (k >= 5 && k <= 7) J[k] = RotateAround(J[k], latAxis, pc, ps);
                    else J[k] = pivot + RotateAround(J[k] - pivot, latAxis, pc, ps);
                }
            }

            // Aerodynamic streaming rudder tail (exact 52/12 bone lengths).
            float segLen = 52f / 12f;
            for (int k = TailBase + 1; k <= TailTip; k++) {
                float t = (k - TailBase) / 12f;
                float wave = (float)Math.Sin(u * Math.PI * 2.0 - t * 2.8) * .12f * t;
                Joint dir = (fwd * (-1.0f) + latAxis * wave + up * (-.12f + .48f * reach * t)).Unit;
                J[k] = J[k - 1] + dir * segLen;
            }
            Open = 1f;
            Expression = new Joint();
        }

        void StartWindowHopDown(Point p, double scale, Rectangle bounds)
        {
            if (winPerchStage == WindowPerchStage.HopDown || winPerchStage == WindowPerchStage.None) return;
            winHopStartX = X; winHopStartY = Y; winHopStartYaw = yaw;
            // Capture the exact currently displayed pose (including tail) so HopDown has ZERO 1-frame snap!
            Joint dummyExpr;
            var disp = FacePose(out dummyExpr);
            Array.Copy(disp, winHopPose, J.Length);
            Array.Copy(winHopPose, J, J.Length);
            winHopOpen = Open;
            winHopExpr = Expression;
            double dx = p.X - X, dy = p.Y - Y;
            double d = Length(dx, dy);
            double shiftX = d > 1 ? Bound(dx / d * 36 * scale, -48 * scale, 48 * scale) : 0;
            double dropY;
            if (winPerchAnchor == PerchAnchorKind.TaskbarTop) {
                dropY = Math.Max(bounds.Top + 92 * scale, Y - 56 * scale);
            } else if (winPerchAnchor == PerchAnchorKind.EdgePeek) {
                shiftX = -winPerchEdgeSide * 64 * scale;
                dropY = Y;
            } else {
                dropY = Math.Max(Y + 46 * scale, Math.Min(Y + 78 * scale, p.Y));
            }
            winHopGoalX = Bound(X + shiftX, bounds.Left + 44 * scale, bounds.Right - 44 * scale);
            winHopGoalY = Bound(dropY, bounds.Top + 92 * scale, bounds.Bottom - 22 * scale);
            winPerchStage = WindowPerchStage.HopDown;
            winPerchAge = 0;
            winTailBlend = 0; // Captured inside winHopPose; smoothly blends out over HopDown!
            winCaptionRide = winInteriorHold = winSidestepping = false;
            winRideVelX = winRideVelY = winRideBrace = winRideTailLag = 0;
            winClickPeekAge = -1; winPeekWeight = winNapWeight = winSidestepBlend = 0;
            winPerchCooldown = 6.0;
        }

        // Advance active-window / taskbar / edge-peek companion state machine.
        // Returns true when this layer owns the frame.
        bool StepWindowPerch(Point p, double now, double dt, double scale, Rectangle bounds, bool onCat, double dx, double dy)
        {
            if (winPerchCooldown > 0) winPerchCooldown = Math.Max(0, winPerchCooldown - dt);

            if (!InputHeld) {
                if (winCaptionRide) ReleasePerchHold();
                winInteriorHold = false;
            }

            // While riding a dragged title bar (#1), holding inside the watched window (#2),
            // mid-flight in a click-triggered CrossHop (#4), or finishing HopDown, InputHeld alone
            // must NOT abort the transition.
            bool allowHeld = (winPerchStage == WindowPerchStage.Perched && (winCaptionRide || winInteriorHold)) ||
                winPerchStage == WindowPerchStage.CrossHop ||
                winPerchStage == WindowPerchStage.HopDown;
            bool hardBlock = (InputHeld && !allowHeld) || Stunned || Pulling || edge != 0 || iconHold || iconDrag ||
                iconTumble > 0 || ToyActive || rolling > 0 || dodging > 0 || striking || taps.Count > 0 ||
                sliderDragging;
            if (hardBlock) {
                if (winPerchStage != WindowPerchStage.None) CancelWindowPerchImmediate();
                winPerchDwell = 0;
                winTailBlend = 0;
                return false;
            }

            // #6: Fullscreen video / PPT / game immediately hops down cleanly and blocks new perching.
            if (fullscreenQuiet) {
                winPerchDwell = 0;
                if (winPerchStage == WindowPerchStage.Approach) {
                    winPerchStage = WindowPerchStage.None;
                    winPerchHwnd = IntPtr.Zero;
                    return false;
                }
                if (winPerchStage == WindowPerchStage.Perched || winPerchStage == WindowPerchStage.HopUp ||
                    winPerchStage == WindowPerchStage.CrossHop) {
                    StartWindowHopDown(p, scale, bounds);
                }
            }

            // 1. Check whether to initiate perching onto a floating window, taskbar, or screen edge.
            if (winPerchStage == WindowPerchStage.None) {
                winTailBlend = Math.Max(0, winTailBlend - dt / .14);
                if (fullscreenQuiet || !winEdge.Valid || winPerchCooldown > 0 || petActive || activeControl != ControlKind.None ||
                    (Living && activity != Activity.Sit && activity != Activity.Watch)) {
                    winPerchDwell = 0;
                    return false;
                }

                Rectangle r = winEdge.Rect;
                double s = Math.Max(.5, scale);
                double curSpd = Length(dx, dy) / Math.Max(.001, dt);
                bool trigger = false;
                double need = .52;

                if (winEdge.AnchorKind == PerchAnchorKind.WindowTop) {
                    bool nearTopBar = p.X >= r.Left + 24 * s && p.X <= r.Right - 24 * s &&
                        Math.Abs(p.Y - r.Top) <= 46 * s && curSpd < 95;
                    bool idleInsideWin = quiet >= 3.0 && r.Contains(p) &&
                        Math.Abs(X - Bound(X, r.Left, r.Right)) < 260 * s &&
                        Math.Abs(Y - r.Top) < 380 * s &&
                        (Resting || activity == Activity.Sit);
                    trigger = nearTopBar || idleInsideWin;
                    need = nearTopBar ? .52 : .40;
                } else if (winEdge.AnchorKind == PerchAnchorKind.TaskbarTop) {
                    // Only hop onto the bottom taskbar when the cursor actively hovers near it —
                    // never yank an idle cat away from the middle of a maximized browser page!
                    bool nearTaskbar = Math.Abs(p.Y - r.Top) <= 46 * s && curSpd < 95;
                    trigger = nearTaskbar;
                    need = .55;
                } else if (winEdge.AnchorKind == PerchAnchorKind.EdgePeek) {
                    // Only peek from the monitor frame when the cursor rests near that side edge.
                    int side = winEdge.EdgeSide < 0 ? -1 : 1;
                    double edgeDist = side < 0 ? (p.X - bounds.Left) : (bounds.Right - p.X);
                    bool nearEdge = edgeDist <= 115 * s && curSpd < 95;
                    trigger = nearEdge;
                    need = .55;
                }

                if (trigger) {
                    winPerchDwell += dt;
                    if (winPerchDwell >= need) {
                        BeginWindowPerch(p, scale, bounds);
                    }
                } else {
                    winPerchDwell = Math.Max(0, winPerchDwell - dt * 2.0);
                }
                if (winPerchStage == WindowPerchStage.None) return false;
            }

            double speedPx = Length(dx, dy) / Math.Max(.001, dt);

            // 2. Approach: real walking/trotting stride to the launch spot.
            if (winPerchStage == WindowPerchStage.Approach) {
                winPerchAge += dt;
                bool anchorMatch = winEdge.Valid && winEdge.AnchorKind == winPerchAnchor &&
                    (winPerchAnchor != PerchAnchorKind.WindowTop || winEdge.Hwnd == winPerchHwnd);
                if (!anchorMatch || winPerchAge > 2.6) {
                    winPerchStage = WindowPerchStage.None;
                    winPerchHwnd = IntPtr.Zero;
                    winPerchCooldown = 3.0;
                    return false;
                }
                winPerchRect = winEdge.Rect;
                ComputePerchSlotForAnchor(winPerchAnchor, winPerchEdgeSide, winPerchRect, bounds, scale,
                    winPerchRect.Left + winPerchRelX, winHopGoalY, out winHopGoalX, out winHopGoalY);
                double launchX = winHopGoalX;
                double launchY = winPerchAnchor == PerchAnchorKind.EdgePeek
                    ? winHopGoalY
                    : (winPerchAnchor == PerchAnchorKind.TaskbarTop
                        ? Math.Max(bounds.Top + 92 * scale, winHopGoalY - 44 * scale)
                        : Math.Min(bounds.Bottom - 24 * scale, winHopGoalY + 44 * scale));
                double remX = (launchX - X) / scale, remY = (launchY - Y) / scale;
                double dist = Length(remX, remY);

                if (speedPx > 340 && Length((p.X - X) / scale, (p.Y - Y) / scale) > 260 &&
                    (winPerchAnchor != PerchAnchorKind.WindowTop || !winPerchRect.Contains(p))) {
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
                else heading = winPerchAnchor == PerchAnchorKind.EdgePeek ? -winPerchEdgeSide * .72 : 0;
                Array.Copy(J, TailBase, winPerchTailFrom, TailBase, TailTip - TailBase + 1);
                AnimateStride(sx, sy, dt);
                BlendTailSegmentChain(J, winPerchTailFrom, J, (float)(1 - Math.Exp(-dt / .038)));
                LookAt(p, dt, scale);
                SyncSmoothTail();
                UpdateLiveliness(p, now, dt, scale);

                if (dist <= 18) {
                    BeginWindowHopUp();
                }
                return true;
            }

            clock += dt;

            // 3. HopUp: crisp crouch -> parabolic feline leap -> cushioned rim sit (gentle glide for EdgePeek).
            if (winPerchStage == WindowPerchStage.HopUp) {
                const double dur = .80;
                winPerchAge += dt;
                double u = Math.Min(1.0, winPerchAge / dur);
                double decay = Math.Exp(-dt / .055);
                moveWeight *= decay;
                runWeight *= decay;
                gaitSpeed *= decay;
                speed *= decay;
                if (winEdge.Valid && winEdge.AnchorKind == winPerchAnchor &&
                    (winPerchAnchor != PerchAnchorKind.WindowTop || winEdge.Hwnd == winPerchHwnd)) {
                    winPerchRect = winEdge.Rect;
                    ComputePerchSlotForAnchor(winPerchAnchor, winPerchEdgeSide, winPerchRect, bounds, scale,
                        winPerchRect.Left + winPerchRelX, winHopGoalY, out winHopGoalX, out winHopGoalY);
                }
                double destYaw = winPerchAnchor == PerchAnchorKind.EdgePeek ? -winPerchEdgeSide * .72 : 0;

                if (winPerchAnchor == PerchAnchorKind.EdgePeek) {
                    float su = (float)Smooth(u);
                    X = winHopStartX + (winHopGoalX - winHopStartX) * su;
                    Y = winHopStartY + (winHopGoalY - winHopStartY) * su;
                    Lift = (float)(10f * Math.Sin(Math.PI * u));
                    double curYaw = winHopStartYaw + AngleDelta(destYaw, winHopStartYaw) * su;
                    yaw = heading = curYaw;
                    SampleCenteredSeat(0, destYaw);
                    double dFrom = AngleDelta(curYaw, winHopStartYaw);
                    double dTo = AngleDelta(curYaw, destYaw);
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
                    Open = winHopOpen + (1f - winHopOpen) * su;
                    Expression = Joint.Mix(winHopExpr, new Joint(), su);
                    Attention = .65f + .25f * su;
                } else {
                    const double tLaunch = .22, tLand = .72;
                    if (u < tLaunch) {
                        double p1 = u / tLaunch;
                        float s1 = (float)Smooth(p1);
                        double jumpYaw = Bound(Math.Atan2(winHopGoalX - winHopStartX, 90.0 * Math.Max(.5, scale)), -.65, .65);
                        winCrossJumpYaw = jumpYaw;
                        X = winHopStartX; Y = winHopStartY; Lift = 0;
                        double curYaw = winHopStartYaw + AngleDelta(jumpYaw, winHopStartYaw) * s1;
                        yaw = heading = curYaw;
                        BuildFelineCrouchPose(curYaw, (float)Smooth(p1));
                        double dFrom = AngleDelta(curYaw, winHopStartYaw);
                        for (int k = 0; k < J.Length; k++) {
                            if (k >= TailBase && k <= TailTip) {
                                winPerchTailFrom[k] = Twist(winHopPose[k], dFrom);
                                winPerchTailTo[k] = J[k];
                            } else {
                                J[k] = k < EarStart
                                    ? Joint.Mix(Twist(winHopPose[k], dFrom), J[k], s1)
                                    : Joint.Mix(winHopPose[k], J[k], s1);
                            }
                        }
                        BlendTailSegmentChain(J, winPerchTailFrom, winPerchTailTo, s1);
                        Array.Copy(J, winJumpCrouch, J.Length);
                        TrackJumpTail(dt);
                        Open = winHopOpen + (1f - winHopOpen) * s1;
                        Expression = Joint.Mix(winHopExpr, new Joint(), s1);
                        Attention = .85f;
                    } else if (u < tLand) {
                        double airU = (u - tLaunch) / (tLand - tLaunch);
                        double horiz = Smooth(airU) * .35 + airU * .65;
                        X = winHopStartX + (winHopGoalX - winHopStartX) * horiz;
                        Y = winHopStartY + (winHopGoalY - winHopStartY) * horiz;
                        Lift = (float)(28.0 * 4.0 * airU * (1.0 - airU));
                        double jumpYaw = winCrossJumpYaw;
                        yaw = heading = jumpYaw;
                        BuildFelineAirborneLeapPose(jumpYaw, airU);
                        if (airU < .14) {
                            float bw = (float)Smooth(airU / .14);
                            for (int k = 0; k < J.Length; k++) {
                                if (k >= TailBase && k <= TailTip) continue;
                                J[k] = Joint.Mix(winJumpCrouch[k], J[k], bw);
                            }
                        }
                        float tStep = (float)(1.0 - Math.Exp(-dt / .042));
                        BlendTailSegmentChain(J, winJumpPrevTail, J, tStep);
                        TrackJumpTail(dt);
                        Attention = .95f;
                    } else {
                        if (!winCrossLanded) {
                            winCrossLanded = true;
                            Array.Copy(J, winHopPose, J.Length);
                            settleVel -= 18.0 * breed.SettleWeight;
                            earBounceVel += 3.0 * breed.EarLiveliness;
                            brakeFx = Math.Max(brakeFx, .34);
                            brakeDirX = Math.Sin(winCrossJumpYaw);
                            brakeDirY = Math.Cos(winCrossJumpYaw);
                        }
                        double p5 = (u - tLand) / (1.0 - tLand);
                        float s5 = (float)Smooth(p5);
                        X = winHopGoalX; Y = winHopGoalY; Lift = 0;
                        double curYaw = winCrossJumpYaw + AngleDelta(destYaw, winCrossJumpYaw) * s5;
                        yaw = heading = curYaw;
                        SampleCenteredSeat(0, destYaw);
                        double dFrom = AngleDelta(curYaw, winCrossJumpYaw);
                        double dTo = AngleDelta(curYaw, destYaw);
                        for (int k = 0; k < J.Length; k++) {
                            if (k >= TailBase && k <= TailTip) {
                                // Rotate the root with the hips, but let the segments trail in world space.
                                winPerchTailFrom[k] = winHopPose[k] + (Twist(winHopPose[TailBase],dFrom)-winHopPose[TailBase]);
                                winPerchTailTo[k] = J[k] + (Twist(J[TailBase],dTo)-J[TailBase]);
                            } else {
                                J[k] = k < EarStart
                                    ? Joint.Mix(Twist(winHopPose[k], dFrom), Twist(J[k], dTo), s5)
                                    : Joint.Mix(winHopPose[k], J[k], s5);
                            }
                        }
                        BlendTailSegmentChain(J, winPerchTailFrom, winPerchTailTo, s5);
                        Attention = .92f;
                    }
                }
                winTailBlend = 0;
                LookAt(p, dt, scale);

                if (u >= 1.0) {
                    winPerchStage = WindowPerchStage.Perched;
                    winPerchAge = 0;
                    winPerchPoseAge = 0;
                    winPerchLostTime = 0;
                    winPerchQuiet = 0;
                    winInteriorHold = InputHeld;
                    winCrossLanded = false;
                    Lift = 0;
                    Hold(p, scale);
                }
                SyncSmoothTail();
                UpdateLiveliness(p, now, dt, scale);
                return true;
            }

            // 4. CrossHop (#4): authentic 5-phase feline window-to-window leap
            //    (1: Turn & Crouch on A -> 2: Hind Push-Off -> 3: High Stretched Bound -> 4: Forepaw Reach -> 5: Cushioned Touchdown & Sit on B).
            if (winPerchStage == WindowPerchStage.CrossHop) {
                winPerchAge += dt;
                double u = Math.Min(1.0, winPerchAge / (winCrossHopDur + .20));
                if (winEdge.Valid && winEdge.AnchorKind == PerchAnchorKind.WindowTop && winEdge.Hwnd == winPerchHwnd) {
                    winPerchRect = winEdge.Rect;
                    ComputePerchSlotForAnchor(PerchAnchorKind.WindowTop, 1, winPerchRect, bounds, scale,
                        winPerchRect.Left + winPerchRelX, winHopGoalY, out winHopGoalX, out winHopGoalY);
                }
                const double tLaunch = .16, tLand = .63;
                Point goalPt = new Point((int)Math.Round(winHopGoalX), (int)Math.Round(winHopGoalY));

                if (u < tLaunch) {
                    double p1 = u / tLaunch;
                    float s1 = (float)Smooth(p1);
                    X = winHopStartX; Y = winHopStartY; Lift = 0;
                    double curYaw = winHopStartYaw + AngleDelta(winCrossJumpYaw, winHopStartYaw) * s1;
                    yaw = heading = curYaw;
                    BuildFelineCrouchPose(curYaw, (float)Smooth(p1));
                    double dFrom = AngleDelta(curYaw, winHopStartYaw);
                    for (int k = 0; k < J.Length; k++) {
                        if (k >= TailBase && k <= TailTip) {
                            winPerchTailFrom[k] = Twist(winHopPose[k], dFrom);
                            winPerchTailTo[k] = J[k];
                        } else {
                            J[k] = k < EarStart
                                ? Joint.Mix(Twist(winHopPose[k], dFrom), J[k], s1)
                                : Joint.Mix(winHopPose[k], J[k], s1);
                        }
                    }
                    BlendTailSegmentChain(J, winPerchTailFrom, winPerchTailTo, s1);
                    Array.Copy(J, winJumpCrouch, J.Length);
                    TrackJumpTail(dt);
                    Open = winHopOpen + (1f - winHopOpen) * s1;
                    Expression = Joint.Mix(winHopExpr, new Joint(), s1);
                    Attention = .95f;
                    LookAt(goalPt, dt, scale);
                } else if (u < tLand) {
                    double airU = (u - tLaunch) / (tLand - tLaunch);
                    double horiz = Smooth(airU) * .35 + airU * .65;
                    X = winHopStartX + (winHopGoalX - winHopStartX) * horiz;
                    Y = winHopStartY + (winHopGoalY - winHopStartY) * horiz;
                    Lift = (float)(winCrossHopPeak * 4.0 * airU * (1.0 - airU));
                    yaw = heading = winCrossJumpYaw;

                    BuildFelineAirborneLeapPose(winCrossJumpYaw, airU);
                    if (airU < .12) {
                        float bw = (float)Smooth(airU / .12);
                        for (int k = 0; k < J.Length; k++) {
                            if (k >= TailBase && k <= TailTip) continue;
                            J[k] = Joint.Mix(winJumpCrouch[k], J[k], bw);
                        }
                    }
                    float tStep = (float)(1.0 - Math.Exp(-dt / .045));
                    BlendTailSegmentChain(J, winJumpPrevTail, J, tStep);
                    TrackJumpTail(dt);
                    Attention = .96f;
                    LookAt(goalPt, dt, scale);
                } else {
                    if (!winCrossLanded) {
                        winCrossLanded = true;
                        Array.Copy(J, winHopPose, J.Length);
                        settleVel -= 22.0 * breed.SettleWeight;
                        earBounceVel += 3.8 * breed.EarLiveliness;
                        brakeFx = Math.Max(brakeFx, .42);
                        brakeDirX = Math.Sin(winCrossJumpYaw);
                        brakeDirY = Math.Cos(winCrossJumpYaw);
                    }
                    double p5 = (u - tLand) / (1.0 - tLand);
                    float s5 = (float)Smooth(p5);
                    X = winHopGoalX; Y = winHopGoalY; Lift = 0;
                    double curYaw = winCrossJumpYaw + AngleDelta(0, winCrossJumpYaw) * s5;
                    yaw = heading = curYaw;

                    SampleCenteredSeat(0, 0);
                    float dip = (float)Math.Sin(Math.Min(1.0, p5 / .40) * Math.PI) * 3.8f;
                    if (dip > .01f) {
                        J[0].Y -= dip * .6f; J[1].Y -= dip * .8f;
                        J[2].Y -= dip; J[3].Y -= dip * .85f; J[4].Y -= dip * .7f;
                        for (int n = 0; n < 4; n++) {
                            int k = 8 + n * 5;
                            J[k].Y -= dip * (n < 2 ? 1f : .6f);
                            J[k + 1].Y -= dip * .45f;
                        }
                    }
                    double dFrom = AngleDelta(curYaw, winCrossJumpYaw);
                    double dTo = AngleDelta(curYaw, 0);
                    for (int k = 0; k < J.Length; k++) {
                        if (k >= TailBase && k <= TailTip) {
                            // Rotate the root with the hips, but let the segments trail in world space.
                            winPerchTailFrom[k] = winHopPose[k] + (Twist(winHopPose[TailBase],dFrom)-winHopPose[TailBase]);
                            winPerchTailTo[k] = J[k] + (Twist(J[TailBase],dTo)-J[TailBase]);
                        } else {
                            J[k] = k < EarStart
                                ? Joint.Mix(Twist(winHopPose[k], dFrom), Twist(J[k], dTo), s5)
                                : Joint.Mix(winHopPose[k], J[k], s5);
                        }
                    }
                    BlendTailSegmentChain(J, winPerchTailFrom, winPerchTailTo, s5);
                    Attention = .92f;
                    LookAt(p, dt, scale);
                }
                winTailBlend = 0;

                if (u >= 1.0) {
                    winPerchStage = WindowPerchStage.Perched;
                    winPerchAge = 0;
                    winPerchPoseAge = 0;
                    winPerchLostTime = 0;
                    winPerchQuiet = 0;
                    winInteriorHold = InputHeld;
                    winCrossLanded = false;
                    Lift = 0;
                    Hold(p, scale);
                }
                SyncSmoothTail();
                UpdateLiveliness(p, now, dt, scale);
                return true;
            }

            // 5. Perched: 60 Hz locked companion on WindowTop / TaskbarTop / EdgePeek!
            if (winPerchStage == WindowPerchStage.Perched) {
                winPerchAge += dt;
                winPerchPoseAge += dt;
                double s = Math.Max(.5, scale);

                bool sameAnchor = winEdge.Valid && winEdge.AnchorKind == winPerchAnchor &&
                    (winPerchAnchor != PerchAnchorKind.WindowTop || winEdge.Hwnd == winPerchHwnd);
                bool launchedCrossHop = false;

                if (sameAnchor) {
                    double dxWin = winEdge.Rect.Left - winPerchRect.Left;
                    double dyWin = winEdge.Rect.Top - winPerchRect.Top;
                    double jumpDist = Length(dxWin, dyWin);
                    double maxJump = winCaptionRide ? 280 * s : 95 * s;
                    if (jumpDist > maxJump && winPerchAnchor == PerchAnchorKind.WindowTop) {
                        sameAnchor = false;
                    } else {
                        winPerchLostTime = 0;
                        winPerchRect = winEdge.Rect;
                        double instVx = dxWin / (Math.Max(.004, dt) * s);
                        double instVy = dyWin / (Math.Max(.004, dt) * s);
                        double rAlpha = 1 - Math.Exp(-dt / .045);
                        winRideVelX += (instVx - winRideVelX) * rAlpha;
                        winRideVelY += (instVy - winRideVelY) * rAlpha;
                    }
                } else {
                    winRideVelX *= Math.Exp(-dt / .05);
                    winRideVelY *= Math.Exp(-dt / .05);
                    // #4: Switching focus (e.g. via Alt+Tab or taskbar) to a neighboring eligible floating window triggers direct CrossHop!
                    if (winPerchAnchor == PerchAnchorKind.WindowTop && winEdge.Valid &&
                        winEdge.AnchorKind == PerchAnchorKind.WindowTop && winEdge.Hwnd != winPerchHwnd &&
                        !winCaptionRide) {
                        double nx, ny;
                        ComputePerchSlotForAnchor(PerchAnchorKind.WindowTop, 1, winEdge.Rect, bounds, scale,
                            X, winEdge.Rect.Top, out nx, out ny);
                        double hopDist = Length((nx - X) / s, (ny - Y) / s);
                        if (hopDist >= 20 && hopDist <= 960) {
                            BeginCrossWindowHop(winEdge, nx, ny, scale);
                            launchedCrossHop = true;
                        }
                    }
                    if (!launchedCrossHop) winPerchLostTime += dt;
                }

                if (launchedCrossHop) {
                    SyncSmoothTail();
                    UpdateLiveliness(p, now, dt, scale);
                    return true;
                }

                // Inertial ride brace & tail lag during fast window dragging (#1).
                double rideSpd = Length(winRideVelX, winRideVelY);
                double targetBrace = winPerchAnchor == PerchAnchorKind.WindowTop
                    ? Smooth((rideSpd - 120) / 380) * (winCaptionRide ? 1.0 : .75)
                    : 0;
                winRideBrace += (targetBrace - winRideBrace) * (1 - Math.Exp(-dt / (targetBrace > winRideBrace ? .05 : .14)));
                if (winRideBrace < .004 && targetBrace == 0) winRideBrace = 0;
                double targetTailLag = Math.Max(-.65, Math.Min(.65, -winRideVelX * .0014));
                winRideTailLag += (targetTailLag - winRideTailLag) * (1 - Math.Exp(-dt / .06));
                if (Math.Abs(winRideTailLag) < .004 && Math.Abs(targetTailLag) < .004) winRideTailLag = 0;

                // #5: Ledge sidestep yielding (turns, rises & walks/trots/scurries/hops along the border
                //     when cursor approaches tabs/buttons) + occasional gentle patrol stroll along the border.
                if (winSidestepGoalCooldown > 0)
                    winSidestepGoalCooldown = Math.Max(0, winSidestepGoalCooldown - dt);
                if (sameAnchor && (winPerchAnchor == PerchAnchorKind.WindowTop || winPerchAnchor == PerchAnchorKind.TaskbarTop)) {
                    double minAbs, maxAbs;
                    GetAnchorSpan(winPerchAnchor, winPerchRect, bounds, scale, out minAbs, out maxAbs);
                    double minRel = minAbs - winPerchRect.Left, maxRel = Math.Max(minRel, maxAbs - winPerchRect.Left);
                    winPerchRelX = Bound(winPerchRelX, minRel, maxRel);
                    winSlideGoalRelX = Bound(winSlideGoalRelX, minRel, maxRel);

                    bool canSidestep = !winCaptionRide && !petActive && !(CanPet && (onCat || petPath > 0)) &&
                        winRideBrace < .15 && (maxRel - minRel) >= 110 * s;
                    if (canSidestep) {
                        bool cursorNearBorder = Math.Abs(p.Y - winPerchRect.Top) <= 44 * s &&
                            Math.Abs(p.X - X) < 58 * s && (dx != 0 || dy != 0);
                        if (cursorNearBorder) {
                            bool keepGoal = winSidestepping && winSidestepGoalCooldown > 0 &&
                                Math.Abs((winPerchRect.Left + winSlideGoalRelX) - p.X) >= 72 * s;
                            if (!keepGoal) {
                                int awayDir = p.X <= X ? 1 : -1;
                                double cand = p.X - winPerchRect.Left + awayDir * 98 * s;
                                if (cand < minRel + 10 * s || cand > maxRel - 10 * s)
                                    cand = p.X - winPerchRect.Left - awayDir * 98 * s;
                                winSlideGoalRelX = Bound(cand, minRel, maxRel);
                                winSidestepGoalCooldown = .22;
                            }
                            winPerchQuiet = 0;
                        } else if (!MusicListening && winNapWeight < .08 && winPerchQuiet > 4.0) {
                            winPatrolTimer -= dt;
                            if (winPatrolTimer <= 0) {
                                winPatrolTimer = 16.0 + random.NextDouble() * 9.0;
                                double shift = (random.Next(2) == 0 ? -1 : 1) * (58 + random.NextDouble() * 34) * s;
                                double targetRel = winPerchRelX + shift;
                                if (targetRel < minRel || targetRel > maxRel) targetRel = winPerchRelX - shift;
                                winSlideGoalRelX = Bound(targetRel, minRel, maxRel);
                            }
                        }
                    }

                    double remModel = (winSlideGoalRelX - winPerchRelX) / s;
                    double cruiseSpeed = breed.Kind == AnimalKind.Cat ? 138.0
                        : breed.Kind == AnimalKind.Dog ? (breed.Key == "pug" ? 120.0 : breed.Key == "dachshund" ? 126.0 : 142.0)
                        : breed.Kind == AnimalKind.Hamster ? 110.0 : 128.0;
                    double targetTurn = breed.Kind == AnimalKind.Cat ? 1.38
                        : breed.Kind == AnimalKind.Dog ? 1.36
                        : breed.Kind == AnimalKind.Hamster ? 1.22 : 1.42;

                    bool wasSidestepping = winSidestepping;
                    bool needMove = !winCaptionRide && (Math.Abs(remModel) > 2.0 ||
                        (wasSidestepping && Math.Abs(winSidestepVel) > 12.0 && Math.Abs(remModel) > .8));
                    if (needMove) {
                        winSidestepping = true;
                        int dir = Math.Abs(remModel) > .5 ? Math.Sign(remModel) : (winSidestepDir != 0 ? winSidestepDir : 1);
                        winSidestepDir = dir;
                        double turnAlign = .30 + .70 * Smooth(winSidestepWalk / .48);
                        double desiredSpd = Math.Min(cruiseSpeed, Math.Abs(remModel) * 4.4) * turnAlign;
                        double targetVel = dir * desiredSpd;
                        double vTau = Math.Abs(targetVel) > Math.Abs(winSidestepVel) ? .08 : .065;
                        winSidestepVel += (targetVel - winSidestepVel) * (1 - Math.Exp(-dt / vTau));
                        double stepModel = winSidestepVel * dt;
                        if (Math.Sign(stepModel) == Math.Sign(remModel) && Math.Abs(stepModel) > Math.Abs(remModel)) {
                            stepModel = remModel;
                            winSidestepVel = 0;
                        }
                        winPerchRelX = Bound(winPerchRelX + stepModel * s, minRel, maxRel);
                        winPerchQuiet = 0;
                    } else {
                        if (wasSidestepping) settleVel -= 6.5 * breed.SettleWeight;
                        winSidestepping = false;
                        winPerchRelX = winSlideGoalRelX;
                        winSidestepVel = 0;
                    }

                    double turnMag = (Math.Abs(remModel) < 22 && !wasSidestepping) ? targetTurn * .78 : targetTurn;
                    double targetYaw = winSidestepping ? winSidestepDir * turnMag : 0.0;
                    double prevYaw = winSidestepYaw;
                    winSidestepYaw += AngleDelta(targetYaw, winSidestepYaw) * (1 - Math.Exp(-dt / (winSidestepping ? .085 : .11)));
                    if (!winSidestepping && Math.Abs(winSidestepYaw) < .004) winSidestepYaw = 0;

                    double walkGoal = winSidestepping
                        ? (.22 + .78 * Smooth(Math.Abs(winSidestepVel) / 26.0))
                        : (Math.Abs(winSidestepYaw) > .12 ? .28 * Smooth((Math.Abs(winSidestepYaw) - .12) / .45) : 0.0);
                    winSidestepWalk += (walkGoal - winSidestepWalk) * (1 - Math.Exp(-dt / (walkGoal > winSidestepWalk ? .085 : .125)));
                    if (winSidestepWalk < .004 && walkGoal == 0) winSidestepWalk = 0;
                    winSidestepBlend = winSidestepWalk;

                    double strideRun = breed.Kind == AnimalKind.Rabbit ? .24
                        : breed.Kind == AnimalKind.Dog ? .16
                        : breed.Kind == AnimalKind.Hamster ? .05 : 0.0;
                    double strideDist = breed.Kind == AnimalKind.Cat ? 40.0 : AnimalStride(strideRun);
                    double yawDelta = Math.Abs(AngleDelta(winSidestepYaw, prevYaw));
                    winSidestepPhase += (Math.Abs(winSidestepVel) * dt) / Math.Max(12.0, strideDist) + yawDelta * .18;

                    double gx, gy;
                    ComputePerchSlotForAnchor(winPerchAnchor, winPerchEdgeSide, winPerchRect, bounds, scale,
                        winPerchRect.Left + winPerchRelX, Y, out gx, out gy);
                    X = gx; Y = gy;
                } else if (sameAnchor && winPerchAnchor == PerchAnchorKind.EdgePeek) {
                    double gx, gy;
                    ComputePerchSlotForAnchor(PerchAnchorKind.EdgePeek, winPerchEdgeSide, winPerchRect, bounds, scale,
                        X, Y, out gx, out gy);
                    X = gx; Y = gy;
                    ResetWindowSidestep();
                }

                // Smoothly unfurl dangling tail (fade out while walking along ledge, drape smoothly after reseating).
                double targetTail = winPerchAnchor == PerchAnchorKind.EdgePeek ? .55
                    : ((winSidestepping || winSidestepWalk > .12) ? 0.0 : 1.0);
                if (winTailBlend < targetTail) winTailBlend = Math.Min(targetTail, winTailBlend + dt / .40);
                else winTailBlend = Math.Max(targetTail, winTailBlend - dt / .20);

                // #2 Curious click-peek envelope & #5 cozy ledge nap state.
                if (winClickPeekAge >= 0) {
                    winClickPeekAge += dt;
                    if (winClickPeekAge >= .85) { winClickPeekAge = -1; winPeekWeight = 0; }
                    else winPeekWeight = Smooth(winClickPeekAge / .14) * (1.0 - Smooth((winClickPeekAge - .42) / .43));
                } else {
                    winPeekWeight = Math.Max(0, winPeekWeight - dt / .18);
                }

                if (winScrollAge >= 0) {
                    winScrollAge += dt;
                    if (winScrollAge >= .62) winScrollAge = -1;
                }
                double targetScroll = winScrollAge >= 0
                    ? Smooth(winScrollAge / .08) * (1.0 - Smooth((winScrollAge - .18) / .44))
                    : 0;
                winScrollStrength += (targetScroll - winScrollStrength) * (1 - Math.Exp(-dt / (targetScroll > winScrollStrength ? .05 : .14)));
                if (winScrollStrength < .004 && targetScroll == 0) winScrollStrength = 0;

                bool calmForNap = !winCaptionRide && !winSidestepping && !petActive && !MusicListening &&
                    winClickPeekAge < 0 && rideSpd < 20 && typingKeyRecent <= 0 &&
                    Length((p.X - X) / s, (p.Y - Y) / s) > 135 && speedPx < 140;
                if (calmForNap) winPerchQuiet += dt;
                else winPerchQuiet = 0;

                double napDelay = MoodSleepiness > .65 ? 12.0 : 20.0;
                double targetNap = winPerchQuiet >= napDelay ? 1.0 : 0.0;
                winNapWeight += (targetNap - winNapWeight) * (1 - Math.Exp(-dt / (targetNap > winNapWeight ? .95 : .22)));
                if (winNapWeight < .004 && targetNap == 0) winNapWeight = 0;

                if (CanPet && !winCaptionRide) {
                    UpdatePetProbe(p, now, dt, scale, onCat, dx, dy);
                } else if (!winCaptionRide && !winSidestepping && onCat && (dx != 0 || dy != 0)) {
                    StartWindowHopDown(p, scale, bounds);
                }

                // Require a brief grace window outside the window before bailing so moving the mouse
                // from Window A over to click neighboring Window B never prematurely drops the cat!
                bool outsideFar = !petActive && !winCaptionRide && !winInteriorHold && winPerchAge > .45 &&
                    Length((p.X - X) / s, (p.Y - Y) / s) > 260 &&
                    (winPerchAnchor != PerchAnchorKind.WindowTop || !winPerchRect.Contains(p));
                if (outsideFar) winFarSweepTime += dt;
                else winFarSweepTime = Math.Max(0, winFarSweepTime - dt * 3.0);
                bool farSweep = outsideFar && ((speedPx > 650 && winFarSweepTime >= .16) || (speedPx > 320 && winFarSweepTime >= .38));
                bool typingClash = !winCaptionRide && IsTypingBlockingCat(scale);
                bool switchedAway = !sameAnchor && winEdge.Valid &&
                    (winEdge.AnchorKind != winPerchAnchor || (winPerchAnchor == PerchAnchorKind.WindowTop && winEdge.Hwnd != winPerchHwnd));

                if (winPerchLostTime > .06 || switchedAway || farSweep || typingClash) {
                    if (winPerchStage == WindowPerchStage.Perched)
                        StartWindowHopDown(p, scale, bounds);
                }

                if (winPerchStage == WindowPerchStage.Perched) {
                    double u = (winPerchPoseAge / Math.Max(2.8, ActionSeconds("sit"))) % 1.0;
                    double baseYaw = winPerchAnchor == PerchAnchorKind.EdgePeek ? -winPerchEdgeSide * .72 : winSidestepYaw;
                    SampleCenteredSeat(u, baseYaw);
                    // Blend real species locomotion (cat walk, dog trot, hamster scurry, rabbit hop) along the ledge!
                    if (winPerchAnchor != PerchAnchorKind.EdgePeek && winSidestepWalk > .004) {
                        Array.Copy(J, winPerchTailFrom, J.Length);
                        float sw = (float)Smooth(winSidestepWalk);
                        float walkAmt = Math.Min(1f, sw * 1.15f);
                        float runAmt = breed.Kind == AnimalKind.Rabbit ? .24f * sw
                            : breed.Kind == AnimalKind.Dog ? .16f * sw
                            : breed.Kind == AnimalKind.Hamster ? .05f * sw : 0f;
                        Pose(clock / 4, winSidestepPhase, baseYaw, walkAmt, runAmt);
                        Array.Copy(J, winPerchTailTo, J.Length);
                        for (int k = 0; k < J.Length; k++) {
                            if (k >= TailBase && k <= TailTip) continue;
                            J[k] = Joint.Mix(winPerchTailFrom[k], winPerchTailTo[k], sw);
                        }
                        BlendTailSegmentChain(J, winPerchTailFrom, winPerchTailTo, sw);
                        Open = 1f;
                        Expression = new Joint();
                        LifeFx = new Joint();
                        animalMove = sw * walkAmt;
                    }
                    yaw = heading = baseYaw;
                    Attention = (float)Math.Max(.25, .92 - .45 * winNapWeight - .24 * winSidestepWalk);
                    Point gazePt = (winClickPeekAge >= 0 && winClickPeekAge < .55) ? winClickPeekTarget : p;
                    LookAt(gazePt, dt, scale);
                    if (breed.Kind == AnimalKind.Cat && winSidestepWalk > .02) SmoothStrideTail(dt);
                    else SyncSmoothTail();
                    UpdateLiveliness(p, now, dt, scale);
                    return true;
                }
            }

            // 6. HopDown: silky hop-off with exact captured-pose continuity (zero 1-frame snap!).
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

        // #6: Fullscreen quiet retreat — when watching fullscreen video / slides / games and the cursor
        // rests idle while the cat sits in the viewing center or bottom subtitle band, gently walk out
        // to the nearest upper-corner quiet margin and settle unobtrusively.
        bool StepFullscreenQuiet(Point p, double now, double dt, double scale, Rectangle bounds, double dx, double dy)
        {
            bool hardBlock = InputHeld || Stunned || Pulling || edge != 0 || iconHold || iconDrag ||
                iconTumble > 0 || ToyActive || rolling > 0 || dodging > 0 || striking || taps.Count > 0 ||
                sliderDragging;
            if (!fullscreenQuiet || hardBlock) {
                fsStillTime = 0;
                fsRetreating = false;
                return false;
            }
            if (dx != 0 || dy != 0) {
                fsStillTime = 0;
                if (fsRetreating) {
                    fsRetreating = false;
                    Hold(p, scale);
                    rejoining = true;
                }
                return false;
            }
            fsStillTime += dt;
            double s = Math.Max(.5, scale);
            bool inViewingZone = (X > bounds.Left + 140 * s && X < bounds.Right - 140 * s) ||
                Y > bounds.Bottom - 240 * s;

            if (!fsRetreating) {
                if (fsStillTime < 1.0 || !inViewingZone) return false;
                if (Living) InterruptLife();
                ClearMomentum();
                ClearExcitement();
                fsRetreating = true;
                double midX = (bounds.Left + bounds.Right) * .5;
                fsGoalX = X < midX ? bounds.Left + 52 * s : bounds.Right - 52 * s;
                fsGoalY = bounds.Top + 112 * s;
            }

            clock += dt;
            double remX = (fsGoalX - X) / s, remY = (fsGoalY - Y) / s;
            double dist = Length(remX, remY);
            if (dist > 3.0) {
                double stepDist = Math.Min(dist, Math.Max(210, Math.Min(310, dist * 1.5)) * dt);
                double sx = remX / dist * stepDist, sy = remY / dist * stepDist;
                X = Bound(X + sx * s, bounds.Left + 44 * s, bounds.Right - 44 * s);
                Y = Bound(Y + sy * s, bounds.Top + 92 * s, bounds.Bottom - 22 * s);
                heading = Bearing(remX, remY);
                AnimateStride(sx, sy, dt);
                LookAt(p, dt, scale);
                SyncSmoothTail();
                UpdateLiveliness(p, now, dt, scale);
                return true;
            }

            X = fsGoalX; Y = fsGoalY;
            fsRetreating = false;
            Hold(p, scale);
            return false;
        }

        // Expressive presentation-only ledge poses (strictly zero foot-slide & rigid tail-base attachment!):
        // - #1 Caption Ride: crouched grip + airplane brace ears during brisk window dragging.
        // - #2 Curious Lean-Down Peek: subtle forward-down chest/head tilt + perked ears toward clicked area.
        // - #3 EdgePeek: cozy inward head lean peeking around the monitor side frame.
        // - #5 Cozy Ledge Nap: relaxed tucked posture + peaceful warm smile + drooping eyelids.
        void ApplyWindowPerchPose(float mask, ref Joint expression)
        {
            if (winPerchStage != WindowPerchStage.Perched || mask <= .005f) return;

            float dyPelvis = 0, dyMid = 0, dyChest = 0, dyNeck = 0, dyHead = 0;
            float dzChest = 0, dzHead = 0, dxHead = 0;

            if (winRideBrace > .01) {
                float bw = (float)Smooth(winRideBrace) * mask;
                dyPelvis -= 2.2f * bw;
                dyMid -= 2.8f * bw;
                dyChest -= 3.4f * bw;
                dyNeck -= 2.9f * bw;
                dyHead -= 2.5f * bw;
                displayed[EarStart].X += .22f * bw;
                displayed[EarStart + 1].X += .22f * bw;
                displayed[EarStart].Y += .26f * bw;
                displayed[EarStart + 1].Y += .26f * bw;
            }

            if (winPeekWeight > .01) {
                float pk = (float)winPeekWeight * mask;
                dyChest -= 1.2f * pk;
                dyNeck -= 1.9f * pk;
                dyHead -= 2.3f * pk;
                dzChest += 1.6f * pk;
                dzHead += 3.2f * pk;
                displayed[EarStart].X -= .18f * pk;
                displayed[EarStart + 1].X -= .18f * pk;
            }

            if (winScrollStrength > .01) {
                float sw = (float)winScrollStrength * mask;
                if (winScrollDir < 0) {
                    dyChest -= .7f * sw;
                    dyNeck -= 1.2f * sw;
                    dyHead -= 1.6f * sw;
                    dzChest += .8f * sw;
                    dzHead += 1.6f * sw;
                } else if (winScrollDir > 0) {
                    dyNeck += .7f * sw;
                    dyHead += 1.1f * sw;
                    dzHead += .9f * sw;
                }
                displayed[EarStart].X -= .11f * sw;
                displayed[EarStart + 1].X -= .11f * sw;
            }

            if (winNapWeight > .01) {
                float nw = (float)Smooth(winNapWeight) * mask;
                dyPelvis -= 2.4f * nw;
                dyMid -= 3.0f * nw;
                dyChest -= 3.2f * nw;
                dyNeck -= 3.4f * nw;
                dyHead -= 3.8f * nw;
                displayed[EarStart].Y += .20f * nw;
                displayed[EarStart + 1].Y += .20f * nw;
                expression.X = Math.Max(expression.X, .48f * nw);
            }

            if (winPerchAnchor == PerchAnchorKind.EdgePeek) {
                dxHead += -winPerchEdgeSide * 5.2f * mask;
                displayed[EarStart].X -= .10f * mask;
                displayed[EarStart + 1].X -= .10f * mask;
            }

            if (winPerchAnchor != PerchAnchorKind.EdgePeek && winSidestepWalk > .01) {
                float sw = (float)Smooth(winSidestepWalk) * mask;
                if (breed.Kind == AnimalKind.Cat) {
                    dzHead += 1.4f * sw;
                    displayed[EarStart].X -= .07f * sw;
                    displayed[EarStart + 1].X -= .07f * sw;
                } else if (breed.Kind == AnimalKind.Dog) {
                    expression.X = Math.Max(expression.X, .26f * sw);
                    float eBob = (float)Math.Sin(winSidestepPhase * Math.PI * 4.0) * .11f * sw;
                    displayed[EarStart].Y += eBob;
                    displayed[EarStart + 1].Y -= eBob;
                    dyHead += (float)Math.Sin(winSidestepPhase * Math.PI * 4.0) * .65f * sw;
                } else if (breed.Kind == AnimalKind.Hamster) {
                    float wad = (float)Math.Sin(winSidestepPhase * Math.PI * 2.0) * .085f * sw;
                    float wc = (float)Math.Cos(wad), ws = (float)Math.Sin(wad);
                    Joint h5 = displayed[5], h6 = displayed[6];
                    displayed[5] = h5 * wc + h6 * ws;
                    displayed[6] = h6 * wc - h5 * ws;
                    dyChest -= .8f * sw;
                } else if (breed.Kind == AnimalKind.Rabbit) {
                    double f = Math.Max(0, Math.Min(1, (winSidestepPhase - Math.Floor(winSidestepPhase) - .28) / .42));
                    float hop = (float)(4 * f * (1 - f)) * sw;
                    dyPelvis += 1.4f * hop;
                    dyMid += 1.8f * hop;
                    dyChest += 2.0f * hop;
                    dyNeck += 2.1f * hop;
                    dyHead += 2.2f * hop;
                    displayed[EarStart].X += .14f * hop;
                    displayed[EarStart + 1].X += .14f * hop;
                }
            }

            if (Math.Abs(dyPelvis) > .001f || Math.Abs(dyChest) > .001f || Math.Abs(dyHead) > .001f ||
                Math.Abs(dzHead) > .001f || Math.Abs(dxHead) > .001f) {
                displayed[0].Y += dyPelvis;
                displayed[1].Y += dyMid;
                displayed[2].Y += dyChest; displayed[2].Z += dzChest;
                displayed[3].Y += dyNeck;  displayed[3].Z += dzHead * .65f; displayed[3].X += dxHead * .55f;
                displayed[4].Y += dyHead;  displayed[4].Z += dzHead;        displayed[4].X += dxHead;
                for (int n = 0; n < 4; n++) {
                    int k = 8 + n * 5;
                    float dy = n < 2 ? dyChest : dyPelvis;
                    displayed[k].Y += dy;
                    displayed[k + 1].Y += dy * .45f;
                }
                if (Math.Abs(dyPelvis) > .001f) {
                    for (int k = TailBase; k <= TailTip; k++)
                        displayed[k].Y += dyPelvis;
                }
            }
        }

        // Smoothly sweep the seated cat's tail LOW around the outside of its hip/hind paw and drape
        // the outer half naturally down over the ledge edge (with inertial whip during window drags,
        // sleepy slow sway during ledge naps, and curious tip-twitch on interior clicks!).
        void ApplyWindowPerchTail(float mask)
        {
            if (breed.Kind != AnimalKind.Cat || winPerchStage != WindowPerchStage.Perched || winTailBlend < .005) return;
            float pw = (float)Smooth(winTailBlend) * mask;
            if (pw <= .005f) return;

            double napSlow = 1.0 - .65 * winNapWeight;
            double peekFlick = winPeekWeight > .05 ? Math.Sin(clock * 14.0) * .28 * winPeekWeight : 0;
            double scrollFlick = winScrollStrength > .02 ? Math.Sin(clock * 11.0) * .22 * winScrollStrength * winScrollDir : 0;
            double sway = Math.Sin(clock * (1.9 * napSlow)) * (.28 * napSlow) +
                winRideTailLag +
                (musicEnergy > .05 ? Math.Sin(musicPhase) * .38 * musicEnergy : 0);
            float sideSign = winPerchSide;
            Joint last = displayed[TailBase];
            for (int k = TailBase + 1; k <= TailTip; k++) {
                float t = (k - TailBase) / 12f;
                Joint raw = displayed[k] - last;
                float segLen = raw.Length;
                last = displayed[k];
                if (segLen < .001f) { displayed[k] = displayed[k - 1]; continue; }

                Joint targetDir;
                if (winPerchAnchor == PerchAnchorKind.EdgePeek) {
                    // EdgePeek: curl tail neatly downward & gently inward along the monitor edge.
                    targetDir = new Joint(-winPerchEdgeSide * (.18f + .22f * t) + (float)(sway * .45 * t),
                        -.76f - .20f * t, .25f * (1f - t)).Unit;
                } else if (t < .42f) {
                    float a = t / .42f;
                    targetDir = new Joint(sideSign * (.96f - .28f * a) + (float)(winRideTailLag * .35 * a),
                        -.26f - .16f * a, .50f + .38f * a).Unit;
                } else {
                    float a = (t - .42f) / .58f;
                    float swingX = (float)(sway * (.30 + .70 * a) + (peekFlick + scrollFlick) * a * a);
                    targetDir = new Joint(sideSign * (.26f * (1f - a)) + swingX, -.86f - .24f * a, .40f * (1f - .55f * a)).Unit;
                }
                Joint rawUnit = raw * (1f / segLen);
                Joint dir = SlerpDirection(rawUnit, targetDir, pw * (.72f + .28f * t), Math.PI);
                displayed[k] = displayed[k - 1] + dir * segLen;
            }
        }
    }
}
