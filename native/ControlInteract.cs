using System;
using System.Drawing;

namespace CatCursorLite
{
    // Interactive reactions when hovering or using UI controls:
    // - Input (Edit / Document / IBEAM): polite non-blocking perch + live typing companion rhythm & subtle dots.
    // - Button (Button / CheckBox / Radio / MenuItem): playful pounce-ready crouch, pre-pounce rump wiggle & tip-flick.
    // - Link (Hyperlink / TabItem / HAND): inquisitive upward peek, curious head-tilt, "?" tail hook & brief "?" mark.
    // - Slider (Slider / Trackbar): focused rail tracking; dragging locks into an excited laser-chase along the track.
    sealed partial class Motion
    {
        ControlHitInfo controlHover;
        TypingFocusInfo typingFocus;
        ControlKind activeControl, pendingControl;
        double controlDwell, controlBlend, controlHoldTime;
        double typingEnergy, typingTarget, typingSwayPhase, typingDotsPhase, typingEarListen;
        double typingKeyRecent, typingGoalX, typingGoalY;
        double typingSettleTime, typingSitBlend, typingSitFromYaw, typingStandBlend, typingTiltPhase, typingPawPhase, typingCompanionDuration;
        readonly Joint[] typingSitFrom = new Joint[EarStart + 2];
        double buttonWiggle;
        double linkMarkAge = -1, linkMarkFx, linkMarkCooldown;
        bool pendingKeyActivity, pendingFocusKey, primaryHeld, sliderDragging;
        bool typingAvoiding, hasTypingAnchor, passiveLargeSuppressed;
        int perchSide = -1, typingAvoidSlot = -1;
        bool hasPerch;
        double perchShiftX, perchShiftY;
        bool hasControlCursor, hasHoverAnchor;
        Point prevControlPt, hoverAnchorPt, typingAnchorCursor;
        double cursorMoveRate;

        public ControlKind ActiveControl { get { return activeControl; } }
        public float ControlBlend { get { return (float)controlBlend; } }
        public float TypingEnergy { get { return (float)typingEnergy; } }
        public float TypingDotsPhase { get { return (float)typingDotsPhase; } }
        public float LinkQuestionFx { get { return (float)linkMarkFx; } }
        public bool SliderDragging { get { return sliderDragging; } }
        public bool TypingAvoiding { get { return typingAvoiding; } }
        internal float TypingSitBlend { get { return (float)typingSitBlend; } }

        public void SetControlHover(ControlHitInfo info, bool keyboardActivity, bool primaryDown)
        {
            controlHover = info;
            if (keyboardActivity) { pendingKeyActivity = true; pendingFocusKey = true; }
            primaryHeld = primaryDown;
        }

        public void SetTypingFocus(TypingFocusInfo info, bool keyboardActivity)
        {
            typingFocus = info;
            if (keyboardActivity) { pendingKeyActivity = true; pendingFocusKey = true; }
        }

        void ClearControlInteract()
        {
            controlHover = new ControlHitInfo();
            typingFocus = new TypingFocusInfo();
            activeControl = pendingControl = ControlKind.None;
            controlDwell = controlBlend = controlHoldTime = 0;
            typingEnergy = typingTarget = typingSwayPhase = typingDotsPhase = typingEarListen = 0;
            typingKeyRecent = typingGoalX = typingGoalY = 0;
            typingSettleTime = typingSitBlend = typingSitFromYaw = typingStandBlend = typingTiltPhase = typingPawPhase = typingCompanionDuration = 0;
            buttonWiggle = 0;
            linkMarkAge = -1; linkMarkFx = linkMarkCooldown = 0;
            pendingKeyActivity = pendingFocusKey = primaryHeld = sliderDragging = false;
            typingAvoiding = hasTypingAnchor = passiveLargeSuppressed = false;
            perchSide = typingAvoidSlot = -1; hasPerch = false;
            perchShiftX = perchShiftY = 0;
            hasControlCursor = hasHoverAnchor = false;
            cursorMoveRate = 0;
        }

        void CancelTypingAvoid()
        {
            typingAvoiding = false;
            typingKeyRecent = 0;
            pendingFocusKey = false;
            hasTypingAnchor = false;
            typingAvoidSlot = -1;
            typingSettleTime = typingSitBlend = typingStandBlend = 0;
        }

        // Visual bounding box of the cat's body + ears in screen pixels at (x, y) and scale.
        internal static RectangleF CatFootprint(double x, double y, double scale)
        {
            float s = (float)Math.Max(.5, scale);
            return new RectangleF((float)x - 44f * s, (float)y - 98f * s, 88f * s, 114f * s);
        }

        internal static bool CatOverlapsRect(double x, double y, double scale, Rectangle rect)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return false;
            RectangleF cat = CatFootprint(x, y, scale);
            return cat.Left < rect.Right && cat.Right > rect.Left &&
                   cat.Top < rect.Bottom && cat.Bottom > rect.Top;
        }

        static double OverlapArea(RectangleF a, Rectangle b)
        {
            double ox = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
            double oy = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
            return (ox > 0 && oy > 0) ? ox * oy : 0;
        }

        // Build the screen rectangle that must stay 100% uncovered while the user is typing
        // (includes active input field / caret reading band + IME candidate clearance below).
        internal static Rectangle BuildTypingProtectRect(TypingFocusInfo info, Point cursor, double scale)
        {
            if (!info.Active) return Rectangle.Empty;
            double s = Math.Max(.5, scale);
            Rectangle fb = info.FieldBounds;
            bool hasField = fb.Width > 8 && fb.Height > 8;

            bool isBarOrCompact = hasField && (!info.LargeArea || fb.Height <= 96 * s);

            if (isBarOrCompact) {
                int padX = (int)Math.Round(10 * s);
                int padTop = (int)Math.Round(8 * s);
                int padBot = (int)Math.Round(16 * s);
                Rectangle r = Rectangle.FromLTRB(fb.Left - padX, fb.Top - padTop, fb.Right + padX, fb.Bottom + padBot);
                if (info.HasCaret && info.CaretRect.Height > 0) {
                    Rectangle cr = Rectangle.FromLTRB(
                        info.CaretRect.Left - (int)Math.Round(24 * s),
                        info.CaretRect.Top - (int)Math.Round(8 * s),
                        info.CaretRect.Right + (int)Math.Round(48 * s),
                        info.CaretRect.Bottom + (int)Math.Round(36 * s));
                    r = Rectangle.Union(r, cr);
                }
                return r;
            }

            if (info.HasCaret && info.CaretRect.Height > 0) {
                Rectangle c = info.CaretRect;
                int left = c.Left - (int)Math.Round(140 * s);
                int right = c.Right + (int)Math.Round(130 * s);
                int top = c.Top - (int)Math.Round(44 * s);
                int bot = c.Bottom + (int)Math.Round(56 * s); // Clears current line + IME candidate bar
                if (hasField) {
                    left = Math.Max(fb.Left - (int)Math.Round(8 * s), left);
                    right = Math.Min(fb.Right + (int)Math.Round(16 * s), right);
                    top = Math.Max(fb.Top - (int)Math.Round(8 * s), top);
                    bot = Math.Min(fb.Bottom + (int)Math.Round(40 * s), bot);
                }
                if (right > left && bot > top)
                    return Rectangle.FromLTRB(left, top, right, bot);
            }

            if (hasField && fb.Width <= 520 * s && fb.Height <= 240 * s) {
                return Rectangle.FromLTRB(
                    fb.Left - (int)Math.Round(8 * s), fb.Top - (int)Math.Round(8 * s),
                    fb.Right + (int)Math.Round(8 * s), fb.Bottom + (int)Math.Round(16 * s));
            }

            if (!hasField || fb.Contains(cursor)) {
                return Rectangle.FromLTRB(
                    cursor.X - (int)Math.Round(120 * s), cursor.Y - (int)Math.Round(40 * s),
                    cursor.X + (int)Math.Round(120 * s), cursor.Y + (int)Math.Round(56 * s));
            }
            return Rectangle.Empty;
        }

        // Choose the nearest monitor-safe slot around protectRect that minimizes visual overlap
        // (0 pixels overlapping the input box / caret band whenever any side fits on screen).
        internal static void ComputeTypingSafeSlot(double curX, double curY, Rectangle protect,
            Rectangle bounds, double scale, int preferSlot, out double goalX, out double goalY, out int chosenSlot)
        {
            double s = Math.Max(.5, scale);
            double minX = bounds.Left + 44 * s, maxX = bounds.Right - 44 * s;
            double minY = bounds.Top + 92 * s, maxY = bounds.Bottom - 22 * s;
            double catHalfW = 48 * s, catHeadH = 108 * s, catFootH = 22 * s;

            double sideY = Bound(Math.Max(curY, protect.Bottom + 6 * s), minY, maxY);
            double[] cx = {
                Bound(protect.Left - catHalfW, minX, maxX),  // 0: Left
                Bound(protect.Right + catHalfW, minX, maxX), // 1: Right
                Bound(curX, minX, maxX),                     // 2: Below (ears clear protect.Bottom)
                Bound(curX, minX, maxX)                      // 3: Above (paws clear protect.Top)
            };
            double[] cy = {
                sideY,
                sideY,
                Bound(protect.Bottom + catHeadH, minY, maxY),
                Bound(protect.Top - catFootH, minY, maxY)
            };

            double bestScore = double.MaxValue;
            goalX = cx[0]; goalY = cy[0]; chosenSlot = 0;
            for (int i = 0; i < 4; i++) {
                double ov = OverlapArea(CatFootprint(cx[i], cy[i], s), protect);
                double dist = Length(cx[i] - curX, cy[i] - curY);
                double bonus = (i == preferSlot) ? -36 * s : 0;
                double score = ov * 1000.0 + dist + bonus;
                if (score < bestScore) {
                    bestScore = score;
                    goalX = cx[i];
                    goalY = cy[i];
                    chosenSlot = i;
                }
            }
        }

        void UpdateTypingKeyWindow(Point p, double dt, double scale)
        {
            if (pendingFocusKey) {
                pendingFocusKey = false;
                typingKeyRecent = 3.2;
                typingAnchorCursor = p;
                hasTypingAnchor = true;
            } else if (typingKeyRecent > 0) {
                typingKeyRecent = Math.Max(0, typingKeyRecent - dt);
            }
            if (hasTypingAnchor &&
                Length(p.X - typingAnchorCursor.X, p.Y - typingAnchorCursor.Y) > 24 * Math.Max(.5, scale)) {
                typingKeyRecent = 0;
                hasTypingAnchor = false;
            }
        }

        bool IsTypingBlockingCat(double scale)
        {
            if (typingKeyRecent <= 0 || !typingFocus.Active) return false;
            Rectangle protect = BuildTypingProtectRect(typingFocus, previous, scale);
            return CatOverlapsRect(X, Y, scale, protect);
        }

        // Active typing avoidance layer: wakes a sitting/idle cat if it covers the focused text field
        // or caret, walks it smoothly to a zero-occlusion safe slot outside the typing/IME zone, and
        // settles into cozy listening posture until typing ends or the user moves the mouse.
        bool StepTypingAvoid(Point p, double now, double dt, double scale, Rectangle bounds, double dx, double dy)
        {
            bool hardBlock = InputHeld || Stunned || Pulling || edge != 0 || iconHold || iconDrag ||
                iconTumble > 0 || ToyActive || rolling > 0 || dodging > 0 || striking || taps.Count > 0 ||
                sliderDragging;

            if (hardBlock || typingKeyRecent <= 0 || !typingFocus.Active) {
                if (typingAvoiding) {
                    if (typingSitBlend > .05 && !Stunned) { ReleasePose(); tailReturn = .24; }
                    typingAvoiding = false;
                    typingAvoidSlot = -1;
                    typingSettleTime = typingSitBlend = typingStandBlend = 0;
                    Hold(p, scale);
                    rejoining = true;
                    dodgePointer = p;
                }
                if (hardBlock) {
                    typingKeyRecent = 0;
                    hasTypingAnchor = false;
                }
                return false;
            }

            Rectangle protect = BuildTypingProtectRect(typingFocus, p, scale);
            if (protect.Width <= 0 || protect.Height <= 0) {
                if (typingAvoiding) {
                    if (typingSitBlend > .05) { ReleasePose(); tailReturn = .24; }
                    typingAvoiding = false;
                    typingAvoidSlot = -1;
                    typingSettleTime = typingSitBlend = typingStandBlend = 0;
                    Hold(p, scale);
                    rejoining = true;
                }
                return false;
            }

            double s = Math.Max(.5, scale);
            Point caretCenter = typingFocus.HasCaret
                ? new Point(typingFocus.CaretRect.Left + typingFocus.CaretRect.Width / 2,
                            typingFocus.CaretRect.Top + typingFocus.CaretRect.Height / 2)
                : new Point(protect.Left + protect.Width / 2, protect.Top + protect.Height / 2);

            if (!typingAvoiding) {
                bool overlaps = CatOverlapsRect(X, Y, scale, protect);
                double caretDist = Length(X - caretCenter.X, Y - caretCenter.Y);
                bool escortNearby = !Living && typingFocus.HasCaret && caretDist <= 340 * s && caretDist > 180 * s;
                bool stayBeside = !Living && typingFocus.HasCaret && !overlaps && caretDist <= 180 * s;
                if (!overlaps && !escortNearby && !stayBeside) return false;
                if (Living) InterruptLife();
                ClearMomentum();
                ClearExcitement();
                typingAvoiding = true;
                typingAvoidSlot = -1;
                typingSettleTime = typingSitBlend = typingStandBlend = 0;
                if (stayBeside) {
                    typingGoalX = X;
                    typingGoalY = Y;
                } else {
                    double anchorX = escortNearby && !overlaps ? caretCenter.X : X;
                    double anchorY = escortNearby && !overlaps ? caretCenter.Y : Y;
                    ComputeTypingSafeSlot(anchorX, anchorY, protect, bounds, scale, typingAvoidSlot,
                        out typingGoalX, out typingGoalY, out typingAvoidSlot);
                }
            } else {
                bool goalOverlaps = CatOverlapsRect(typingGoalX, typingGoalY, scale, protect);
                bool caretDriftedFar = typingFocus.HasCaret &&
                    Length(caretCenter.X - typingGoalX, caretCenter.Y - typingGoalY) > 220 * s;
                if (goalOverlaps || caretDriftedFar) {
                    double anchorX = goalOverlaps ? X : caretCenter.X;
                    double anchorY = goalOverlaps ? Y : caretCenter.Y;
                    ComputeTypingSafeSlot(anchorX, anchorY, protect, bounds, scale, typingAvoidSlot,
                        out typingGoalX, out typingGoalY, out typingAvoidSlot);
                }
            }

            clock += dt;
            quiet = 0;
            idleReset = true;

            double remX = (typingGoalX - X) / s, remY = (typingGoalY - Y) / s;
            double dist = Length(remX, remY);
            Point lookTarget = caretCenter;

            if (dist > 2.5) {
                if (typingSitBlend > .05) {
                    ReleasePose();
                    typingStandBlend = .14;
                }
                typingSettleTime = 0;
                typingSitBlend = 0;
                double stepDist = Math.Min(dist, Math.Max(165, dist * 4.2) * dt);
                double sx = remX / dist * stepDist, sy = remY / dist * stepDist;
                X = Bound(X + sx * s, bounds.Left + 40 * s, bounds.Right - 40 * s);
                Y = Bound(Y + sy * s, bounds.Top + 92 * s, bounds.Bottom - 22 * s);
                heading = Bearing(remX, remY);
                AnimateStride(sx, sy, dt);
                if (typingStandBlend > 0) {
                    typingStandBlend = Math.Max(0, typingStandBlend - dt);
                    float sw = (float)Smooth(typingStandBlend / .14);
                    for (int k = 0; k < J.Length; k++) {
                        if (k >= TailBase && k <= TailTip) continue;
                        J[k] = Joint.Mix(J[k], outgoing[k], sw);
                    }
                    BlendTailSegmentChain(J, J, outgoing, sw);
                }
            } else {
                typingStandBlend = 0;
                X = typingGoalX;
                Y = typingGoalY;
                double lookYaw = Bearing(lookTarget.X - X, lookTarget.Y - Y);
                heading = lookYaw;
                typingSettleTime += dt;
                if (typingSettleTime >= .25 && typingSitBlend <= 0) {
                    Array.Copy(J, typingSitFrom, J.Length);
                    typingSitFromYaw = yaw;
                }
                if (typingSettleTime >= .25)
                    typingSitBlend = Math.Min(1.0, typingSitBlend + dt / .45);
                if (typingSitBlend > .005) {
                    float sb = (float)Smooth(typingSitBlend);
                    int sitId = clips["sit"];
                    double sitU = (clock / Math.Max(2.8, lengths[sitId])) % 1.0;
                    double sitYaw = Math.Max(-.95, Math.Min(.95, lookYaw));
                    double curYaw = typingSitFromYaw + AngleDelta(sitYaw, typingSitFromYaw) * sb;
                    yaw = heading = curYaw;
                    SampleCenteredSeat(sitU, sitYaw);
                    double dFrom = AngleDelta(curYaw, typingSitFromYaw);
                    double dTo = AngleDelta(curYaw, sitYaw);
                    for (int k = 0; k < J.Length; k++) {
                        if (k >= TailBase && k <= TailTip) {
                            winPerchTailFrom[k] = Twist(typingSitFrom[k], dFrom);
                            winPerchTailTo[k] = Twist(J[k], dTo);
                        } else {
                            J[k] = k < EarStart
                                ? Joint.Mix(Twist(typingSitFrom[k], dFrom), Twist(J[k], dTo), sb)
                                : Joint.Mix(typingSitFrom[k], J[k], sb);
                        }
                    }
                    BlendTailSegmentChain(J, winPerchTailFrom, winPerchTailTo, sb);
                    // Cute alternating front-paw "air-typing / kneading" pats while listening closely!
                    if (typingSitBlend > .40 && typingEnergy > .20) {
                        float pawW = (float)(Smooth((typingSitBlend - .40) / .35) * typingEnergy);
                        float liftL = (float)Math.Max(0, Math.Sin(typingPawPhase)) * 3.2f * pawW;
                        float liftR = (float)Math.Max(0, -Math.Sin(typingPawPhase)) * 3.2f * pawW;
                        J[10].Y += liftL; J[11].Y += liftL; J[9].Y += liftL * .5f;
                        J[15].Y += liftR; J[16].Y += liftR; J[14].Y += liftR * .5f;
                    }
                } else {
                    AnimateStride(0, 0, dt);
                }
            }

            LookAt(lookTarget, dt, scale);
            SyncSmoothTail();
            UpdateLiveliness(p, now, dt, scale);
            return true;
        }

        void UpdateControlInteract(Point p, double dt, double scale)
        {
            double curSpd = hasControlCursor
                ? Length(p.X - prevControlPt.X, p.Y - prevControlPt.Y) / Math.Max(.001, dt * Math.Max(.5, scale))
                : 0;
            prevControlPt = p;
            hasControlCursor = true;
            double moveTau = curSpd > cursorMoveRate ? .025 : .13;
            cursorMoveRate += (curSpd - cursorMoveRate) * (1 - Math.Exp(-dt / moveTau));
            if (cursorMoveRate < .5 && curSpd == 0) cursorMoveRate = 0;

            if (linkMarkCooldown > 0) linkMarkCooldown = Math.Max(0, linkMarkCooldown - dt);
            if (linkMarkAge >= 0) {
                linkMarkAge += dt;
                if (linkMarkAge >= .95) { linkMarkAge = -1; linkMarkFx = 0; }
                else linkMarkFx = Smooth(linkMarkAge / .12) * (1 - Smooth((linkMarkAge - .64) / .31));
            }

            bool hardBlocked = Stunned || Pulling || edge != 0 || iconHold || iconDrag || iconTumble > 0 ||
                ToyActive || rolling > 0 || dodging > 0 || Meow > .05f ||
                (Living && activity != Activity.Sit && activity != Activity.Watch);

            // Preserve slider drag lock right through the initial grab tap on a real desktop!
            if (!hardBlocked && primaryHeld &&
                (sliderDragging || activeControl == ControlKind.Slider || controlHover.Kind == ControlKind.Slider)) {
                sliderDragging = true;
                activeControl = ControlKind.Slider;
                pendingControl = ControlKind.Slider;
                controlDwell = .2;
            } else if (!primaryHeld || hardBlocked) {
                sliderDragging = false;
            }

            bool blocked = hardBlocked || (striking && !sliderDragging);

            if (blocked) {
                controlDwell = 0;
                pendingControl = ControlKind.None;
                controlBlend = Math.Max(0, controlBlend - dt / .12);
                if (controlBlend <= .01) { activeControl = ControlKind.None; controlHoldTime = 0; hasPerch = false; }
                hasHoverAnchor = false;
                typingTarget = 0;
                typingEnergy = Math.Max(0, typingEnergy - dt / .25);
                typingEarListen = Math.Max(0, typingEarListen - dt / .20);
                buttonWiggle = Math.Max(0, buttonWiggle - dt / .12);
                pendingKeyActivity = false;
                return;
            }

            // Control perching is ONLY for hovering/resting on a control (or typing / dragging a slider).
            // Never hijack active mouse movement across a browser page, editor, or toolbar — otherwise
            // locking perchSide prevents the cat from turning left/right and makes it translate sideways!
            double anchorDrift = hasHoverAnchor
                ? Length(p.X - hoverAnchorPt.X, p.Y - hoverAnchorPt.Y) / Math.Max(.5, scale)
                : 0;
            bool activelyMoving = !sliderDragging && (cursorMoveRate > 80 || (curSpd > 25 && anchorDrift > 26));

            if (!sliderDragging) {
                ControlKind sensed = controlHover.Kind;
                if (activelyMoving || pendingKeyActivity || typingAvoiding ||
                    sensed != ControlKind.Input || !controlHover.LargeArea)
                    passiveLargeSuppressed = false;
                // Immediate promotion to Input if actively avoiding a focused typing field, or typing while over an input field.
                if (typingAvoiding) {
                    activeControl = ControlKind.Input;
                    pendingControl = ControlKind.Input;
                    controlDwell = .2;
                } else if (pendingKeyActivity && !activelyMoving && (sensed == ControlKind.Input || activeControl == ControlKind.Input)) {
                    activeControl = ControlKind.Input;
                    pendingControl = ControlKind.Input;
                    controlDwell = .2;
                    if (!hasHoverAnchor) { hoverAnchorPt = p; hasHoverAnchor = true; }
                } else if (activelyMoving || (passiveLargeSuppressed && sensed == ControlKind.Input && controlHover.LargeArea)) {
                    pendingControl = ControlKind.None;
                    controlDwell = 0;
                    if (activelyMoving) hasHoverAnchor = false;
                } else if (sensed != ControlKind.None) {
                    if (sensed == pendingControl) controlDwell += dt;
                    else { pendingControl = sensed; controlDwell = 0; hoverAnchorPt = p; hasHoverAnchor = true; }
                    if (controlDwell >= .13) {
                        if (activeControl != sensed) {
                            activeControl = sensed;
                            controlHoldTime = 0;
                            hoverAnchorPt = p;
                            hasHoverAnchor = true;
                            if (sensed == ControlKind.Link && linkMarkCooldown <= 0) {
                                linkMarkAge = 0;
                                linkMarkCooldown = 3.5;
                            }
                        }
                    }
                } else {
                    pendingControl = ControlKind.None;
                    controlDwell = 0;
                    hasHoverAnchor = false;
                }
            }

            bool engaged = sliderDragging || typingAvoiding || (!activelyMoving && activeControl != ControlKind.None &&
                (controlHover.Kind == activeControl || (activeControl == ControlKind.Input && typingEnergy > .1)));
            // Do not hold a permanent LargeArea crouch retreat on a passive webpage/editor with zero typing.
            if (activeControl == ControlKind.Input && controlHover.LargeArea && !typingAvoiding &&
                typingEnergy < .05 && controlHoldTime > 1.2) {
                engaged = false;
                passiveLargeSuppressed = true;
            }
            double targetBlend = engaged ? 1.0 : 0.0;
            controlBlend += (targetBlend - controlBlend) * (1 - Math.Exp(-dt / (engaged ? .14 : .09)));
            if (!engaged && controlBlend < .015) {
                controlBlend = 0;
                activeControl = ControlKind.None;
                controlHoldTime = 0;
                hasPerch = false;
            } else if (engaged) {
                controlHoldTime += dt;
            }

            // Smooth, continuous typing companion rhythm (zero discontinuous phase jumps on keystrokes!).
            if (pendingKeyActivity && activeControl == ControlKind.Input) {
                typingTarget = 1.0;
                typingEarListen = Math.Min(1.0, typingEarListen + .35);
            } else {
                typingTarget = Math.Max(0, typingTarget - dt / (activeControl == ControlKind.Input ? .90 : .25));
                typingEarListen = Math.Max(0, typingEarListen - dt / .32);
            }
            double eTau = typingTarget > typingEnergy ? .18 : .35;
            typingEnergy += (typingTarget - typingEnergy) * (1 - Math.Exp(-dt / eTau));
            if (typingEnergy < .004 && typingTarget <= 0) typingEnergy = 0;
            if (typingEnergy > .01) {
                // Smooth, expressive typing companion phases: gentle listening nod, lateral sway,
                // alternating curious head-tilt, rhythmic front-paw "air-typing", and pill dots.
                typingSwayPhase += dt * (2.5 + .45 * typingEnergy);
                typingTiltPhase += dt * 1.45;
                typingPawPhase += dt * (5.2 + 1.8 * typingEnergy);
                typingDotsPhase += dt * 1.25;
                typingCompanionDuration += dt;
                if (typingSwayPhase > Math.PI * 200) typingSwayPhase -= Math.PI * 200;
                if (typingTiltPhase > Math.PI * 200) typingTiltPhase -= Math.PI * 200;
                if (typingPawPhase > Math.PI * 200) typingPawPhase -= Math.PI * 200;
                if (typingDotsPhase > 1000) typingDotsPhase -= 1000;
            } else {
                typingCompanionDuration = Math.Max(0, typingCompanionDuration - dt * 1.5);
            }
            pendingKeyActivity = false;

            // Playful pre-pounce rump wiggle after dwelling on a Button (yields during music).
            double targetWiggle = (activeControl == ControlKind.Button && controlBlend > .65 &&
                controlHoldTime > .32 && speed < 22 && musicEnergy < .25) ? 1.0 : 0.0;
            buttonWiggle += (targetWiggle - buttonWiggle) * (1 - Math.Exp(-dt / .14));
            if (buttonWiggle < .005 && targetWiggle == 0) buttonWiggle = 0;
        }

        // Politely guide the cat to perch beside (never on top of!) the hovered UI control,
        // using locked side hysteresis, top-bar vertical-clearance awareness, and rate-limited
        // smoothing so sweeping left/right across top tabs or wide controls NEVER flashes!
        void AdjustControlGoal(ref double gx, ref double gy, double tx, double ty, double dt, double scale, Rectangle area)
        {
            if (Living || Busy || rejoining) {
                perchShiftX = perchShiftY = 0;
                hasPerch = false;
                return;
            }
            if (activeControl == ControlKind.None || controlBlend < .01) {
                if (Math.Abs(perchShiftX) > .05 || Math.Abs(perchShiftY) > .05) {
                    double decay = Math.Exp(-dt / .12);
                    perchShiftX *= decay;
                    perchShiftY *= decay;
                    gx = Bound(gx + perchShiftX, area.Left + 40 * scale, area.Right - 40 * scale);
                    gy = Bound(gy + perchShiftY, area.Top + 92 * scale, area.Bottom - 22 * scale);
                } else {
                    perchShiftX = perchShiftY = 0;
                }
                hasPerch = false;
                return;
            }

            double px = gx, py = gy;
            Rectangle r = controlHover.Bounds;
            bool hasCompactRect = !controlHover.LargeArea && r.Width > 8 && r.Height > 8;
            double refCenterX = hasCompactRect ? r.Left + r.Width * .5 : tx;
            if (!hasPerch) {
                perchSide = X <= refCenterX ? -1 : 1;
                hasPerch = true;
            }

            // Near the top edge (e.g. browser tab bar, top address bar, top menu/toolbar),
            // the cat's floor is already clamped below at area.Top + 92*scale so it does not
            // cover the control. Never shove the cat wildly left/right across top-bar tabs!
            bool topBar = ty <= area.Top + 82 * scale || (hasCompactRect && r.Bottom <= area.Top + 88 * scale);

            if (activeControl == ControlKind.Slider) {
                // Keep the cat's ears (~66*scale above motion.Y) completely clear of the slider track and thumb!
                double below = r.Height > 4 && r.Height < 120 * scale
                    ? Math.Max(ty + 72 * scale, r.Bottom + 62 * scale)
                    : ty + 74 * scale;
                if (below > area.Bottom - 24 * scale) {
                    below = Math.Min(ty - 16 * scale, (r.Height > 4 ? r.Top : ty) - 10 * scale);
                }
                // During slider dragging, let Follow()'s natural horizontal offset trail behind
                // the moving thumb so the cat turns cleanly left/right instead of locking on one side!
                px = (topBar || sliderDragging) ? gx : tx + perchSide * 40 * scale;
                py = below;
            } else if (topBar) {
                // Stay smoothly aligned underneath the top bar looking up (zero horizontal tab-flipping).
                px = gx;
                py = Math.Max(gy, area.Top + 92 * scale);
            } else if (activeControl == ControlKind.Input) {
                if (hasCompactRect) {
                    double leftSlot = r.Left - 52 * scale;
                    double rightSlot = r.Right + 52 * scale;
                    int side = perchSide;
                    if (side < 0 && leftSlot < area.Left + 46 * scale) side = 1;
                    if (side > 0 && rightSlot > area.Right - 46 * scale) side = -1;
                    double sideX = side < 0 ? leftSlot : rightSlot;
                    // If the input box is wide so jumping to its outer corner is far from the cursor,
                    // perch politely below the input box with full ear clearance (+96*scale) instead of covering text.
                    if (Math.Abs(sideX - tx) > 125 * scale && r.Bottom + 96 * scale <= area.Bottom - 24 * scale) {
                        px = gx;
                        py = r.Bottom + 96 * scale;
                    } else {
                        perchSide = side;
                        px = sideX;
                        py = r.Bottom + 16 * scale;
                    }
                } else {
                    // Large text editor / document: politely maintain wide side clearance using locked perchSide.
                    int side = perchSide;
                    double minClear = 96 * scale;
                    if (tx + side * minClear < area.Left + 46 * scale || tx + side * minClear > area.Right - 46 * scale)
                        side = -side;
                    perchSide = side;
                    double desiredX = tx + side * minClear;
                    if ((side < 0 && gx > desiredX) || (side > 0 && gx < desiredX)) px = desiredX;
                    py = Math.Max(gy, ty + 28 * scale);
                }
            } else if (activeControl == ControlKind.Button || activeControl == ControlKind.Link) {
                if (hasCompactRect) {
                    double margin = activeControl == ControlKind.Button ? 42 * scale : 46 * scale;
                    double leftSlot = r.Left - margin;
                    double rightSlot = r.Right + margin;
                    int side = perchSide;
                    if (side < 0 && leftSlot < area.Left + 46 * scale) side = 1;
                    if (side > 0 && rightSlot > area.Right - 46 * scale) side = -1;
                    double sideX = side < 0 ? leftSlot : rightSlot;
                    if (Math.Abs(sideX - tx) > 115 * scale && r.Bottom + 72 * scale <= area.Bottom - 24 * scale) {
                        px = gx;
                        py = r.Bottom + 68 * scale;
                    } else {
                        perchSide = side;
                        px = sideX;
                        py = r.Top + r.Height * .5 + 16 * scale;
                    }
                }
            }

            px = Bound(px, area.Left + 40 * scale, area.Right - 40 * scale);
            py = Bound(py, area.Top + 92 * scale, area.Bottom - 22 * scale);
            double w = Smooth(controlBlend);
            double wantX = (px - gx) * w;
            double wantY = (py - gy) * w;

            // Smooth, rate-limited perch shift guarantees zero single-frame teleportation.
            double alpha = 1 - Math.Exp(-dt / .12);
            double maxStep = 280 * scale * Math.Max(.005, dt);
            double stepX = (wantX - perchShiftX) * alpha;
            double stepY = (wantY - perchShiftY) * alpha;
            double stepLen = Length(stepX, stepY);
            if (stepLen > maxStep) {
                stepX *= maxStep / stepLen;
                stepY *= maxStep / stepLen;
            }
            perchShiftX += stepX;
            perchShiftY += stepY;

            gx = Bound(gx + perchShiftX, area.Left + 40 * scale, area.Right - 40 * scale);
            gy = Bound(gy + perchShiftY, area.Top + 92 * scale, area.Bottom - 22 * scale);
        }

        // Subtle alternating front-paw "air-typing / kneading" pat on J[] while hovering beside an active Input box.
        void ApplyHoverTypingCompanion(double dt)
        {
            if (Living || typingAvoiding || activeControl != ControlKind.Input || controlBlend <= .65 ||
                typingEnergy <= .18 || speed >= 10 || controlHoldTime <= .45 ||
                returning > 0 || rolling > 0 || dodging > 0 || striking || taps.Count > 0)
                return;
            float pawW = (float)(Smooth((controlBlend - .65) / .35) * typingEnergy);
            float liftL = (float)Math.Max(0, Math.Sin(typingPawPhase)) * 2.6f * pawW;
            float liftR = (float)Math.Max(0, -Math.Sin(typingPawPhase)) * 2.6f * pawW;
            J[9].Y += liftL * .5f;  J[10].Y += liftL; J[11].Y += liftL;
            J[14].Y += liftR * .5f; J[15].Y += liftR; J[16].Y += liftR;
        }

        // Expressive presentation-only control postures (zero foot-slide, invariant tail bone lengths).
        void ApplyControlPose(float mask, ref Joint expression)
        {
            if (activeControl == ControlKind.None || controlBlend < .01 || mask <= .005f ||
                Stunned || Pulling || iconDrag || iconTumble > 0 || rolling > 0 || dodging > 0)
                return;

            float w = (float)Smooth(controlBlend) * mask;
            if (w <= .005f) return;

            if (activeControl == ControlKind.Input) {
                // Cozy, lively typing companion beside the input box: silky listening nod (no vertical jitter),
                // rhythmic lateral sway, adorable alternating curious head-tilt, alternating ear swivel & warm smile!
                float nod = typingEnergy > .02
                    ? (float)(Math.Sin(typingSwayPhase) * 1.35 * typingEnergy) * w : 0f;
                float latSway = typingEnergy > .02
                    ? (float)(Math.Sin(typingSwayPhase * .85) * 2.1 * typingEnergy) * w : 0f;
                float headTilt = typingEnergy > .02
                    ? (float)(Math.Sin(typingTiltPhase) * .165 * typingEnergy) * w : 0f;
                Joint rightAxis = new Joint((float)Math.Cos(yaw), 0f, -(float)Math.Sin(yaw));
                Joint sh = rightAxis * latSway;

                float dyPelvis = -1.3f * w;
                float dyChest = -2.3f * w;
                displayed[0].Y += dyPelvis;
                displayed[1] += new Joint(0, -1.9f * w, 0) + sh * .38f;
                displayed[2] += new Joint(0, dyChest, 0) + sh * .78f;
                displayed[3] += new Joint(0, -1.8f * w + nod * .65f, 0) + sh * .92f;
                displayed[4] += new Joint(0, -1.4f * w + nod, 0) + sh;
                for (int n = 0; n < 4; n++) {
                    int k = 8 + n * 5;
                    float dy = n < 2 ? dyChest : dyPelvis;
                    displayed[k] += new Joint(0, dy, 0) + sh * (n < 2 ? .68f : .22f);
                    displayed[k + 1] += new Joint(0, dy * .45f, 0) + sh * (n < 2 ? .32f : .10f);
                }
                for (int k = TailBase; k <= TailTip; k++) displayed[k].Y += dyPelvis;

                if (Math.Abs(headTilt) > .001f) {
                    float tc = (float)Math.Cos(headTilt), ts = (float)Math.Sin(headTilt);
                    Joint h5 = displayed[5], h6 = displayed[6];
                    displayed[5] = h5 * tc + h6 * ts;
                    displayed[6] = h6 * tc - h5 * ts;
                }

                if (typingEnergy > .02) {
                    float earWave = (float)Math.Sin(typingSwayPhase * 1.15);
                    float earL = (float)((.07 + .09 * Math.Max(0f, earWave)) * typingEarListen * breed.EarLiveliness) * w;
                    float earR = (float)((.07 + .09 * Math.Max(0f, -earWave)) * typingEarListen * breed.EarLiveliness) * w;
                    displayed[EarStart].X -= earL;
                    displayed[EarStart + 1].X -= earR;
                    expression.X = Math.Max(expression.X, (float)(.28 * typingEnergy * w));
                }
            } else if (activeControl == ControlKind.Button) {
                // Playful feline hunter crouch: chest down, haunches subtly raised, cute pre-pounce rump wiggle!
                float bw = w * (float)(1.0 - Smooth(musicEnergy));
                if (bw <= .005f) return;
                float dyPelvis = 1.4f * bw;
                float dyChest = -3.3f * bw;
                displayed[0].Y += dyPelvis;
                displayed[1].Y += -.8f * bw;
                displayed[2].Y += dyChest;
                displayed[3].Y += -2.7f * bw;
                displayed[4].Y += -2.1f * bw;
                for (int n = 0; n < 4; n++) {
                    int k = 8 + n * 5;
                    float dy = n < 2 ? dyChest : dyPelvis;
                    displayed[k].Y += dy;
                    displayed[k + 1].Y += dy * .45f;
                }
                for (int k = TailBase; k <= TailTip; k++) displayed[k].Y += dyPelvis;

                if (buttonWiggle > .01) {
                    Joint rightAxis = new Joint((float)Math.Cos(yaw), 0f, -(float)Math.Sin(yaw));
                    float wig = (float)(Math.Sin(clock * 11.5) * 1.55 * buttonWiggle) * bw;
                    Joint sh = rightAxis * wig;
                    displayed[0] += sh;
                    displayed[1] += sh * .50f;
                    // Hind hips & knees follow softly; hind paws stay 100% anchored!
                    displayed[18] += sh * .85f; displayed[19] += sh * .40f;
                    displayed[23] += sh * .85f; displayed[24] += sh * .40f;
                    for (int k = TailBase; k <= TailTip; k++) displayed[k] += sh;
                }
                // Crisp hunter ears perked forward
                displayed[EarStart].X -= .20f * bw;
                displayed[EarStart + 1].X -= .20f * bw;
            } else if (activeControl == ControlKind.Link) {
                // Curious upward peek ("what's behind this link?") + asymmetric playful ears
                float dyChest = .7f * w;
                displayed[2].Y += dyChest;
                displayed[3].Y += 1.6f * w;
                displayed[4].Y += 2.2f * w;
                displayed[8].Y += dyChest; displayed[9].Y += dyChest * .45f;
                displayed[13].Y += dyChest; displayed[14].Y += dyChest * .45f;
                int perkSide = tiltSign >= 0 ? 0 : 1;
                displayed[EarStart + perkSide].X -= .18f * w;
                displayed[EarStart + (1 - perkSide)].Y += .18f * w;
            } else if (activeControl == ControlKind.Slider) {
                // Focused rail tracking; dragging turns into an excited laser-chase!
                float sw = sliderDragging ? w : w * (float)(1.0 - Smooth(musicEnergy));
                if (sw <= .005f) return;
                float dyChest = (sliderDragging ? -2.4f : -1.8f) * sw;
                displayed[1].Y += dyChest * .55f;
                displayed[2].Y += dyChest;
                displayed[3].Y += dyChest * .75f;
                displayed[4].Y += dyChest * .55f;
                displayed[8].Y += dyChest; displayed[9].Y += dyChest * .45f;
                displayed[13].Y += dyChest; displayed[14].Y += dyChest * .45f;
                float perk = (sliderDragging ? .26f : .18f) * sw;
                displayed[EarStart].X -= perk;
                displayed[EarStart + 1].X -= perk;
                if (sliderDragging)
                    expression.X = Math.Max(expression.X, .30f * sw);
            }
        }
    }
}
