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
        ControlKind activeControl, pendingControl;
        double controlDwell, controlBlend, controlHoldTime;
        double typingEnergy, typingTarget, typingSwayPhase, typingDotsPhase, typingEarListen;
        double buttonWiggle;
        double linkMarkAge = -1, linkMarkFx, linkMarkCooldown;
        bool pendingKeyActivity, primaryHeld, sliderDragging;
        int perchSide = -1;
        bool hasPerch;
        double perchShiftX, perchShiftY;
        bool hasControlCursor, hasHoverAnchor;
        Point prevControlPt, hoverAnchorPt;
        double cursorMoveRate;

        public ControlKind ActiveControl { get { return activeControl; } }
        public float ControlBlend { get { return (float)controlBlend; } }
        public float TypingEnergy { get { return (float)typingEnergy; } }
        public float TypingDotsPhase { get { return (float)typingDotsPhase; } }
        public float LinkQuestionFx { get { return (float)linkMarkFx; } }
        public bool SliderDragging { get { return sliderDragging; } }

        public void SetControlHover(ControlHitInfo info, bool keyboardActivity, bool primaryDown)
        {
            controlHover = info;
            if (keyboardActivity) pendingKeyActivity = true;
            primaryHeld = primaryDown;
        }

        void ClearControlInteract()
        {
            controlHover = new ControlHitInfo();
            activeControl = pendingControl = ControlKind.None;
            controlDwell = controlBlend = controlHoldTime = 0;
            typingEnergy = typingTarget = typingSwayPhase = typingDotsPhase = typingEarListen = 0;
            buttonWiggle = 0;
            linkMarkAge = -1; linkMarkFx = linkMarkCooldown = 0;
            pendingKeyActivity = primaryHeld = sliderDragging = false;
            perchSide = -1; hasPerch = false;
            perchShiftX = perchShiftY = 0;
            hasControlCursor = hasHoverAnchor = false;
            cursorMoveRate = 0;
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
                // Immediate promotion to Input if keyboard typing occurs while over an input field.
                if (pendingKeyActivity && !activelyMoving && (sensed == ControlKind.Input || activeControl == ControlKind.Input)) {
                    activeControl = ControlKind.Input;
                    pendingControl = ControlKind.Input;
                    controlDwell = .2;
                    if (!hasHoverAnchor) { hoverAnchorPt = p; hasHoverAnchor = true; }
                } else if (activelyMoving) {
                    pendingControl = ControlKind.None;
                    controlDwell = 0;
                    hasHoverAnchor = false;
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

            bool engaged = sliderDragging || (!activelyMoving && activeControl != ControlKind.None &&
                (controlHover.Kind == activeControl || (activeControl == ControlKind.Input && typingEnergy > .1)));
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
                // Slow, soothing ~0.75 Hz head sway and smooth ~1.1 Hz pill-dot wave.
                typingSwayPhase += dt * (4.2 + .8 * typingEnergy);
                typingDotsPhase += dt * 1.15;
                if (typingSwayPhase > Math.PI * 200) typingSwayPhase -= Math.PI * 200;
                if (typingDotsPhase > 1000) typingDotsPhase -= 1000;
            }
            pendingKeyActivity = false;

            // Playful pre-pounce rump wiggle after dwelling on a Button.
            double targetWiggle = (activeControl == ControlKind.Button && controlBlend > .65 &&
                controlHoldTime > .32 && speed < 22) ? 1.0 : 0.0;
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
                    double leftSlot = r.Left - 46 * scale;
                    double rightSlot = r.Right + 46 * scale;
                    int side = perchSide;
                    if (side < 0 && leftSlot < area.Left + 46 * scale) side = 1;
                    if (side > 0 && rightSlot > area.Right - 46 * scale) side = -1;
                    double sideX = side < 0 ? leftSlot : rightSlot;
                    // If the input box is wide so jumping to its outer corner is far from the cursor,
                    // perch politely below the input box instead of warping horizontally across it.
                    if (Math.Abs(sideX - tx) > 125 * scale && r.Bottom + 72 * scale <= area.Bottom - 24 * scale) {
                        px = gx;
                        py = r.Bottom + 70 * scale;
                    } else {
                        perchSide = side;
                        px = sideX;
                        py = r.Bottom + 16 * scale;
                    }
                } else {
                    // Large text editor / document: politely maintain side clearance using locked perchSide.
                    int side = perchSide;
                    double minClear = 84 * scale;
                    if (tx + side * minClear < area.Left + 46 * scale || tx + side * minClear > area.Right - 46 * scale)
                        side = -side;
                    perchSide = side;
                    double desiredX = tx + side * minClear;
                    if ((side < 0 && gx > desiredX) || (side > 0 && gx < desiredX)) px = desiredX;
                    py = Math.Max(gy, ty + 20 * scale);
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

        // Expressive presentation-only control postures (zero foot-slide, invariant tail bone lengths).
        void ApplyControlPose(float mask, ref Joint expression)
        {
            if (activeControl == ControlKind.None || controlBlend < .01 || mask <= .005f ||
                Stunned || Pulling || iconDrag || iconTumble > 0 || rolling > 0 || dodging > 0)
                return;

            float w = (float)Smooth(controlBlend) * mask;
            if (w <= .005f) return;

            if (activeControl == ControlKind.Input) {
                // Cozy, steady relaxed perch beside the input box; gentle low-frequency listening
                // sway and soft ear perk while typing — zero jerky head bobbing!
                float gentleBob = typingEnergy > .02
                    ? (float)(Math.Sin(typingSwayPhase) * .38 * typingEnergy) : 0f;
                float dyPelvis = -1.3f * w;
                float dyChest = -2.3f * w;
                displayed[0].Y += dyPelvis;
                displayed[1].Y += -1.9f * w;
                displayed[2].Y += dyChest;
                displayed[3].Y += -1.8f * w + gentleBob * .65f;
                displayed[4].Y += -1.4f * w + gentleBob;
                for (int n = 0; n < 4; n++) {
                    int k = 8 + n * 5;
                    float dy = n < 2 ? dyChest : dyPelvis;
                    displayed[k].Y += dy;
                    displayed[k + 1].Y += dy * .45f;
                }
                for (int k = TailBase; k <= TailTip; k++) displayed[k].Y += dyPelvis;

                if (typingEnergy > .02) {
                    float earPerkSoft = (float)(.07 * typingEarListen * breed.EarLiveliness) * w;
                    displayed[EarStart].X -= earPerkSoft;
                    displayed[EarStart + 1].X -= earPerkSoft;
                    expression.X = Math.Max(expression.X, (float)(.18 * typingEnergy * w));
                }
            } else if (activeControl == ControlKind.Button) {
                // Playful feline hunter crouch: chest down, haunches subtly raised, cute pre-pounce rump wiggle!
                float dyPelvis = 1.4f * w;
                float dyChest = -3.3f * w;
                displayed[0].Y += dyPelvis;
                displayed[1].Y += -.8f * w;
                displayed[2].Y += dyChest;
                displayed[3].Y += -2.7f * w;
                displayed[4].Y += -2.1f * w;
                for (int n = 0; n < 4; n++) {
                    int k = 8 + n * 5;
                    float dy = n < 2 ? dyChest : dyPelvis;
                    displayed[k].Y += dy;
                    displayed[k + 1].Y += dy * .45f;
                }
                for (int k = TailBase; k <= TailTip; k++) displayed[k].Y += dyPelvis;

                if (buttonWiggle > .01) {
                    Joint rightAxis = new Joint((float)Math.Cos(yaw), 0f, -(float)Math.Sin(yaw));
                    float wig = (float)(Math.Sin(clock * 11.5) * 1.55 * buttonWiggle) * w;
                    Joint sh = rightAxis * wig;
                    displayed[0] += sh;
                    displayed[1] += sh * .50f;
                    // Hind hips & knees follow softly; hind paws stay 100% anchored!
                    displayed[18] += sh * .85f; displayed[19] += sh * .40f;
                    displayed[23] += sh * .85f; displayed[24] += sh * .40f;
                    for (int k = TailBase; k <= TailTip; k++) displayed[k] += sh;
                }
                // Crisp hunter ears perked forward
                displayed[EarStart].X -= .20f * w;
                displayed[EarStart + 1].X -= .20f * w;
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
                float dyChest = (sliderDragging ? -2.4f : -1.8f) * w;
                displayed[1].Y += dyChest * .55f;
                displayed[2].Y += dyChest;
                displayed[3].Y += dyChest * .75f;
                displayed[4].Y += dyChest * .55f;
                displayed[8].Y += dyChest; displayed[9].Y += dyChest * .45f;
                displayed[13].Y += dyChest; displayed[14].Y += dyChest * .45f;
                float perk = (sliderDragging ? .26f : .18f) * w;
                displayed[EarStart].X -= perk;
                displayed[EarStart + 1].X -= perk;
                if (sliderDragging)
                    expression.X = Math.Max(expression.X, .30f * w);
            }
        }
    }
}
