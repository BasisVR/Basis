using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// Hands one panel slider to a thumbstick, so a value can be tuned while looking at what it
    /// changes instead of at the menu. The bind is taken from the slider's own options window —
    /// the same hover gesture that offers a reset (<see cref="BasisPanelResetGesture"/>) — and the
    /// hand that opened that window owns the stick: forward raises the value, back lowers it, for
    /// as long as the bind is held. Each hand's stick has two directions, forward/back and
    /// sideways, and each of them can have a slider; the menu's own sliders take forward/back.
    /// Other sliders come in through <see cref="BasisJoystickTarget"/>.
    ///
    /// <para>
    /// The bind is kept on the slider's <see cref="BasisSettingsBinding{T}"/> rather than the
    /// control, because the control is destroyed the moment the menu closes — which is exactly when
    /// the stick becomes useful. A rebuilt page re-adopts its slider through
    /// <see cref="NotifySliderCreated"/> so the handle tracks the stick again when the menu returns.
    /// </para>
    ///
    /// <para>
    /// A sweep is treated like a drag: the value moves live but only reaches disk when the stick
    /// comes back to centre.
    /// </para>
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisPanelJoystickBind
    {
        /// <summary>
        /// Deflection below this reads as a stick at rest. Deliberately well past the pointer
        /// deadzone: a bound slider answers a resting hand for as long as the bind lives, so
        /// hardware drift that is harmless for walking would otherwise wander the value all day.
        /// </summary>
        private const float StickDeadzone = 0.2f;

        /// <summary>Shortest sweep honoured, so a tiny sweep time can't make the stick uncontrollable.</summary>
        private const float MinimumSweepSeconds = 0.25f;

        /// <summary>How often a sweep tells the setting's listeners. See <see cref="BasisJoystickTarget.Move"/>.</summary>
        private const float LiveApplyInterval = 0.1f;

        private static BasisJoystickBinding[] _binds = MakeBinds();

        /// <summary>
        /// The direction each hand's stick went off in, left hand first. It stands until the stick is
        /// back at centre: a thumb pushing one way always slips a little the other way.
        /// </summary>
        private static BasisStickAxis?[] _pushed = new BasisStickAxis?[2];

        private static BasisHeldStick[] _held = MakeHeld();

        private static bool _ticking;

        private static BasisHeldStick[] MakeHeld() => new[] { new BasisHeldStick(BasisLocks.LeftThumbstick), new BasisHeldStick(BasisLocks.RightThumbstick) };

        private static BasisJoystickBinding[] MakeBinds() => new[]
        {
            new BasisJoystickBinding(BasisBoneTrackedRole.LeftHand, BasisStickAxis.Vertical),
            new BasisJoystickBinding(BasisBoneTrackedRole.LeftHand, BasisStickAxis.Horizontal),
            new BasisJoystickBinding(BasisBoneTrackedRole.RightHand, BasisStickAxis.Vertical),
            new BasisJoystickBinding(BasisBoneTrackedRole.RightHand, BasisStickAxis.Horizontal),
        };

        /// <summary>Both directions of both sticks, bound or not.</summary>
        public static IReadOnlyList<BasisJoystickBinding> Binds => _binds;

        /// <summary>True while a stick is driving something.</summary>
        public static bool HasBinding
        {
            get
            {
                foreach (BasisJoystickBinding bind in _binds)
                {
                    if (bind.Target != null)
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        /// <summary>Raised when the bind is taken or dropped, for anything showing its state.</summary>
        public static event Action StateChanged;

        /// <summary>Gives every stick back. A sweep in progress is written out first rather than lost.</summary>
        public static void Clear() => Unbind(target => true);

        /// <summary>Gives back the sticks of the targets that fit, as <see cref="Clear"/> does.</summary>
        public static void Unbind(Predicate<BasisJoystickTarget> fits)
        {
            bool dropped = false;
            foreach (BasisJoystickBinding bind in _binds)
            {
                if (bind.Target != null && fits(bind.Target))
                {
                    bind.Drop();
                    dropped = true;
                }
            }
            if (!dropped)
            {
                return;
            }
            if (!HasBinding)
            {
                StopTicking();
            }
            StateChanged?.Invoke();
        }

        /// <summary>True when <paramref name="slider"/> is being driven.</summary>
        public static bool IsBound(PanelSlider slider) => FindBind(slider) != null;

        private static BasisJoystickBinding FindBind(PanelSlider slider)
        {
            if (slider == null)
            {
                return null;
            }
            foreach (BasisJoystickBinding bind in _binds)
            {
                if (bind.Target is SliderTarget target && ReferenceEquals(target.Slider, slider))
                {
                    return bind;
                }
            }
            return null;
        }

        /// <summary>True while a direction of this role's stick belongs to a slider.</summary>
        public static bool CapturesStick(BasisBoneTrackedRole role) => IsTaken(role, BasisStickAxis.Vertical) || IsTaken(role, BasisStickAxis.Horizontal);

        /// <summary>True while this direction of this role's stick belongs to a slider.</summary>
        public static bool IsTaken(BasisBoneTrackedRole role, BasisStickAxis axis)
        {
            foreach (BasisJoystickBinding bind in _binds)
            {
                if (bind.Role == role && bind.Axis == axis)
                {
                    return bind.Target != null;
                }
            }
            return false;
        }

        /// <summary>This role's stick, for what that hand holds at a distance.</summary>
        public static BasisHeldStick Held(BasisBoneTrackedRole role) => _held[role == BasisBoneTrackedRole.LeftHand ? 0 : 1];

        /// <summary>How far this role's stick pushes what the hand holds at a distance. Nothing while a slider has that direction.</summary>
        /// <param name="raw">The stick before any deadzone.</param>
        public static float HeldPush(BasisBoneTrackedRole role, BasisPickupInteractable holder, Vector2 raw)
        {
            return IsTaken(role, BasisStickAxis.Vertical) ? 0f : Held(role).Read(holder, DirectionOf(role, raw), Response(raw.y));
        }

        /// <summary>Call once a frame, before anything held asks for its stick.</summary>
        internal static void TickHeld()
        {
            TickHeld(BasisBoneTrackedRole.LeftHand);
            TickHeld(BasisBoneTrackedRole.RightHand);
        }

        private static void TickHeld(BasisBoneTrackedRole role)
        {
            BasisHeldStick held = Held(role);
            held.Tick(!held.Taken || DirectionOf(role, ReadStick(role)) == null);
        }

        /// <summary>
        /// What is left of this role's stick for walking, turning and flying: <paramref name="axis"/>
        /// itself while nothing else has the stick, and otherwise only a push in the free direction.
        /// </summary>
        /// <param name="raw">The same stick before any deadzone, which tells where the push went.</param>
        public static Vector2 LeftOver(BasisBoneTrackedRole role, Vector2 axis, Vector2 raw)
        {
            bool held = (role == BasisBoneTrackedRole.LeftHand || role == BasisBoneTrackedRole.RightHand) && Held(role).Taken;
            if (!CapturesStick(role) && !held)
            {
                return axis;
            }
            BasisStickAxis? pushed = DirectionOf(role, raw);
            if (pushed == null || IsTaken(role, pushed.Value) || (held && pushed.Value == BasisStickAxis.Vertical))
            {
                return Vector2.zero;
            }
            return pushed.Value == BasisStickAxis.Vertical ? new Vector2(0f, axis.y) : new Vector2(axis.x, 0f);
        }

        private static BasisStickAxis? DirectionOf(BasisBoneTrackedRole role, Vector2 raw)
        {
            int hand = role == BasisBoneTrackedRole.LeftHand ? 0 : 1;
            float x = Mathf.Abs(raw.x), y = Mathf.Abs(raw.y);
            if (Mathf.Max(x, y) <= StickDeadzone)
            {
                _pushed[hand] = null;
            }
            else
            {
                _pushed[hand] ??= y >= x ? BasisStickAxis.Vertical : BasisStickAxis.Horizontal;
            }
            return _pushed[hand];
        }

        /// <summary>
        /// Puts this slider's thumbstick option on its open options window: bind it to the hand that
        /// opened the window, or give the stick back when that hand already has it. Adds nothing
        /// when there is no stick behind the gesture — desktop, or a pointer that isn't a hand — or
        /// when a stick could not drive the slider, so the window never offers what it can't do.
        ///
        /// <para>
        /// The hand is resolved here, while the gesture that opened the window is still known, and
        /// the button remembers it: the window outlives the gesture by however long it is left up.
        /// </para>
        /// </summary>
        public static void AddDialogueOption(PanelSlider slider, BasisMenuDialoguePanel dialogue)
        {
            if (slider == null || dialogue == null) return;

            if (IsBound(slider))
            {
                dialogue.EnableAlternate(BasisLocalization.Get("ui.joystickBind.unbind"), () => Unbind(target => target is SliderTarget bound && ReferenceEquals(bound.Slider, slider)));
                return;
            }

            if (!CanBind(slider)) return;

            BasisInput input = BasisPanelResetGesture.GestureDevice;
            if (input == null || !input.TryGetRole(out BasisBoneTrackedRole role)) return;
            if (role != BasisBoneTrackedRole.LeftHand && role != BasisBoneTrackedRole.RightHand) return;

            // "This" rather than the hand's name: the window was opened by the hand that is about
            // to own the stick, so there is nothing to disambiguate.
            dialogue.EnableAlternate(BasisLocalization.Get("ui.joystickBind.bind"), () =>
            {
                if (CanBind(slider))
                {
                    Bind(new SliderTarget(slider), role);
                }
            });
        }

        /// <summary>
        /// True when a stick could drive <paramref name="slider"/> at all: it has to be usable, and
        /// it has to have a range to move through.
        /// </summary>
        private static bool CanBind(PanelSlider slider) =>
            slider != null && slider.IsInteractable && slider.Settings.SliderMax > slider.Settings.SliderMin;

        /// <summary>
        /// Hands <paramref name="target"/> to one direction of <paramref name="role"/>'s stick,
        /// replacing whatever that was driving before: the newer bind is the one just asked for. A
        /// target has one stick at a time, so it leaves the one it was on.
        /// </summary>
        /// <param name="sweepSeconds">Seconds across the whole range, or null for the setting.</param>
        /// <returns>False when there is no range to move through.</returns>
        public static bool Bind(BasisJoystickTarget target, BasisBoneTrackedRole role, BasisStickAxis axis = BasisStickAxis.Vertical, bool invert = false, float? sweepSeconds = null)
        {
            if (role != BasisBoneTrackedRole.LeftHand && role != BasisBoneTrackedRole.RightHand || !target.TryReadRange(out _, out _, out _))
            {
                return false;
            }
            foreach (BasisJoystickBinding bind in _binds)
            {
                if (bind.Role == role && bind.Axis == axis || bind.Target != null && bind.Target.IsSameAs(target))
                {
                    // A sweep still running on the outgoing slider is written out rather than dropped.
                    bind.Drop();
                }
            }
            foreach (BasisJoystickBinding bind in _binds)
            {
                if (bind.Role == role && bind.Axis == axis)
                {
                    bind.Take(target, invert, sweepSeconds);
                }
            }
            StartTicking();
            StateChanged?.Invoke();

            // Felt on the hand that now owns the stick, which is not necessarily the hand that
            // pressed the button in the window.
            BasisInput device = ResolveDevice(role);
            if (device != null)
            {
                device.PlayHaptic(0.1f, 0.6f, 0.5f);
            }
            return true;
        }

        /// <summary>
        /// Re-adopts a slider rebuilt on the same setting the stick is already driving, so a
        /// reopened menu shows the live handle instead of one frozen where the page left it.
        /// </summary>
        public static void NotifySliderCreated(PanelSlider slider)
        {
            if (slider == null)
            {
                return;
            }
            foreach (BasisJoystickBinding bind in _binds)
            {
                if (bind.Target is SliderTarget target && target.Adopt(slider, bind.Sweeping))
                {
                    StateChanged?.Invoke();
                    return;
                }
            }
        }

        /// <summary>A line for each slider that is on a stick, for the controller settings.</summary>
        public static string StatusText
        {
            get
            {
                if (!HasBinding) return BasisLocalization.Get("settings.controls.joystickBind.status.none");

                List<string> lines = new List<string>(_binds.Length);
                foreach (BasisJoystickBinding bind in _binds)
                {
                    if (bind.Target == null)
                    {
                        continue;
                    }
                    string label = string.IsNullOrEmpty(bind.Target.Label) ? BasisLocalization.Get("settings.controls.joystickBind.status.unnamed") : bind.Target.Label;
                    lines.Add(bind.Axis == BasisStickAxis.Vertical
                        ? string.Format(BasisLocalization.Get("settings.controls.joystickBind.status.bound"), label, HandName(bind.Role))
                        : string.Format(BasisLocalization.Get("settings.controls.joystickBind.status.boundSideways"), label, StickName(bind.Role)));
                }
                return string.Join("\n", lines);
            }
        }

        /// <summary>
        /// What a hovered control should add to its tooltip: a reminder of which stick moves it.
        /// Null for anything not on a stick right now — the offer to take one lives in the control's
        /// options window, which the reset hint already points at.
        /// </summary>
        public static string HintFor(PanelComponent component)
        {
            BasisJoystickBinding bind = FindBind(component as PanelSlider);
            return bind != null ? string.Format(BasisLocalization.Get("ui.joystickBind.hint.bound"), HandName(bind.Role)) : null;
        }

        /// <summary>The stick and its direction, for a hint with little room.</summary>
        public static string ShortHintFor(BasisJoystickBinding bind) => StickName(bind.Role) + ": " + DirectionName(bind.Axis);

        public static string StickName(BasisBoneTrackedRole role) =>
            BasisLocalization.Get(role == BasisBoneTrackedRole.LeftHand ? "ui.joystickBind.stick.left" : "ui.joystickBind.stick.right");

        public static string DirectionName(BasisStickAxis axis) =>
            BasisLocalization.Get(axis == BasisStickAxis.Vertical ? "ui.joystickBind.direction.vertical" : "ui.joystickBind.direction.horizontal");

        private static string HandName(BasisBoneTrackedRole role) =>
            BasisLocalization.Get(role == BasisBoneTrackedRole.LeftHand ? "ui.hand.left" : "ui.hand.right");

        private static void StartTicking()
        {
            if (_ticking) return;
            _ticking = true;
            BasisFrameClock.OnTick += Tick;
            BasisFrameClock.AddRequest();
        }

        private static void StopTicking()
        {
            if (!_ticking) return;
            _ticking = false;
            BasisFrameClock.OnTick -= Tick;
            BasisFrameClock.RemoveRequest();
        }

        private static void Tick() => Advance(ReadStick, Time.unscaledDeltaTime, Time.unscaledTime);

        /// <summary>One frame of the hands' raw sticks.</summary>
        internal static void Advance(Func<BasisBoneTrackedRole, Vector2> stickOf, float deltaTime, float now)
        {
            // A destroyed control with no setting behind it leaves nothing to drive. Callback-only
            // sliders die with their menu; bound ones outlive it.
            Unbind(IsGone);
            foreach (BasisJoystickBinding bind in _binds)
            {
                // A listener of the last one may have dropped this one.
                if (bind.Target == null)
                {
                    continue;
                }
                Vector2 stick = stickOf(bind.Role);
                float pushed = !bind.Target.CanMove || DirectionOf(bind.Role, stick) != bind.Axis ? 0f
                    : Response(bind.Axis == BasisStickAxis.Vertical ? stick.y : stick.x);
                float seconds = Mathf.Max(MinimumSweepSeconds, bind.SweepSeconds ?? BasisSettingsDefaults.JoystickBindSweepSeconds.RawValue);
                bind.Advance(pushed, seconds, deltaTime, now, LiveApplyInterval);
            }
        }

        [NoAutoStaticsCleanup] private static readonly Predicate<BasisJoystickTarget> IsGone = target => !target.IsAlive;

        [NoAutoStaticsCleanup] private static readonly Func<BasisBoneTrackedRole, Vector2> ReadStick = role =>
        {
            BasisInput input = ResolveDevice(role);
            return input != null ? input.CurrentInputState.Primary2DAxisRaw : Vector2.zero;
        };

        /// <summary>Stick deflection past the deadzone, remapped so it starts from a crawl.</summary>
        private static float Response(float push)
        {
            float magnitude = Mathf.Abs(push);
            if (magnitude <= StickDeadzone)
            {
                return 0f;
            }
            return Mathf.Sign(push) * ((magnitude - StickDeadzone) / (1f - StickDeadzone));
        }

        /// <summary>
        /// The device holding the bound role right now. Resolved every tick rather than held: a
        /// controller that sleeps and comes back is a new device for the same hand, and the bind
        /// belongs to the hand.
        /// </summary>
        private static BasisInput ResolveDevice(BasisBoneTrackedRole role)
        {
            BasisDeviceManagement management = BasisDeviceManagement.Instance;
            if (management == null) return null;

            BasisObservableList<BasisInput> devices = management.AllInputDevices;
            int count = devices.Count;
            for (int Index = 0; Index < count; Index++)
            {
                BasisInput input = devices[Index];
                if (input != null && input.TryGetRole(out BasisBoneTrackedRole found) && found == role)
                {
                    return input;
                }
            }
            return null;
        }

        /// <summary>
        /// A slider of the menu. It lives on through its setting once the menu closes; one without a
        /// setting goes with its page.
        /// </summary>
        private sealed class SliderTarget : BasisJoystickTarget
        {
            private readonly BasisSettingsBinding<float> _binding;
            private float _min, _max;
            private bool _wholeNumbers, _hasRange;

            public SliderTarget(PanelSlider slider)
            {
                Slider = slider;
                _binding = slider.SettingsBinding;
                Label = slider.Descriptor != null ? slider.Descriptor.Title : null;
            }

            public PanelSlider Slider { get; private set; }
            public override string Label { get; }
            public override bool IsAlive => Slider != null || _binding != null;

            /// <summary>Where a sweep starts from — whatever the setting is worth right now.</summary>
            public override float Current => _binding != null ? _binding.RawValue : Slider != null ? Slider.Value : _min;

            public override bool IsSameAs(BasisJoystickTarget other) =>
                other is SliderTarget slider && (_binding != null ? ReferenceEquals(slider._binding, _binding) : ReferenceEquals(slider.Slider, Slider));

            /// <summary>Takes a slider rebuilt on the same setting.</summary>
            public bool Adopt(PanelSlider slider, bool sweeping)
            {
                if (_binding == null || !ReferenceEquals(slider.SettingsBinding, _binding) || ReferenceEquals(slider, Slider))
                {
                    return false;
                }
                Slider = slider;
                if (sweeping)
                {
                    Slider.SetExternalDrive(true);
                }
                return true;
            }

            /// <summary>
            /// Takes the range from the live control. Re-read every tick: a bound ceiling can move
            /// while the panel is up (<see cref="BasisAudioRangeSliderLimit"/>), and a slider handed
            /// its settings after its binding would otherwise be driven against the prefab's range.
            /// </summary>
            public override bool TryReadRange(out float min, out float max, out bool wholeNumbers)
            {
                if (Slider != null)
                {
                    PanelSlider.SliderSettings settings = Slider.Settings;
                    if (settings.SliderMax > settings.SliderMin)
                    {
                        _min = settings.SliderMin;
                        _max = settings.SliderMax;
                        _wholeNumbers = settings.UseWholeNumbers;
                        _hasRange = true;
                    }
                }
                min = _min;
                max = _max;
                wholeNumbers = _wholeNumbers;
                return _hasRange;
            }

            /// <summary>
            /// Animates like a drag for as long as the stick is over, which also shows which slider
            /// the stick has hold of when several are on screen.
            /// </summary>
            public override void Begin()
            {
                if (Slider != null)
                {
                    Slider.SetExternalDrive(true);
                }
            }

            /// <summary>
            /// Moves the handle and the value in force without saving. A dragged slider behaves the
            /// same way — the write happens when it is let go — and anything reading
            /// <see cref="BasisSettingsBinding{T}.RawValue"/> per frame picks this up immediately.
            /// </summary>
            public override void Move(float value, bool notify)
            {
                value = Quantized(value);
                if (Slider != null && value != Slider.Value)
                {
                    Slider.SetValueWithoutNotify(value);
                    Slider.ReportDriven(value, _binding == null);
                }
                if (_binding == null)
                {
                    return;
                }
                _binding.SetValueWithoutNotify(value);

                // Settings that apply from OnChanged instead of reading RawValue would otherwise sit
                // still until the stick came back.
                if (!notify)
                {
                    return;
                }
                if (Slider != null && Slider.AppliesWhileDragging)
                {
                    _binding.PreviewValue(value);
                }
                else
                {
                    _binding.OnChanged?.Invoke(value);
                }
            }

            /// <summary>
            /// Goes through the control so its callback runs and its binding is written exactly as a
            /// released drag would write it — one disk write per sweep, not per frame.
            /// </summary>
            public override void End(float value)
            {
                value = Quantized(value);
                if (Slider != null)
                {
                    Slider.SetExternalDrive(false);
                    Slider.ApplyDrivenValue(value);
                    Slider.CloseDrag();
                    return;
                }
                _binding?.SetValue(value);
            }

            private float Quantized(float value)
            {
                if (Slider != null)
                {
                    value = Slider.Snap(value);
                }
                return _wholeNumbers ? Mathf.Round(value) : value;
            }
        }
    }
}
