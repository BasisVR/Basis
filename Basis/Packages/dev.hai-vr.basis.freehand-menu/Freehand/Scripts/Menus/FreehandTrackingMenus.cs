// The Tracking entry of the main menu and the pages under it: Face tracking, Eye tracking (with its Rotation limits) and Eye position. They hold what Basis' Settings used to show for
// the avatar. Built through the same API as the other menus of ours (Menus/FreehandOwnMenus.cs, which this is a part of); the values are Basis' own settings and the local avatar's eye
// components, read live, so nothing is kept here except the eye component of the avatar that is worn.
// The numeric values are sliders of ours (0-100 of the range of the value), their rows show that percentage.

using System;
using Basis.BasisUI;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using HVR.Basis.Comms;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed partial class FreehandOwnMenus
    {
        internal readonly FreehandOwnMenu Tracking = new FreehandOwnMenu { Key = KeyTracking, TitleText = T_Tracking };
        private readonly FreehandOwnMenu _faceTracking = new FreehandOwnMenu { Key = KeyTracking + "/face", TitleText = T_FaceTracking };
        private readonly FreehandOwnMenu _eyeTracking = new FreehandOwnMenu { Key = KeyTracking + "/eyes", TitleText = T_EyeTracking };
        private readonly FreehandOwnMenu _eyePosition = new FreehandOwnMenu { Key = KeyTracking + "/eye-position", TitleText = T_EyePosition };
        private readonly FreehandOwnMenu _rotationLimits = new FreehandOwnMenu { Key = KeyTracking + "/eyes/rotation-limits", TitleText = T_OverrideLimits };

        private BasisAvatar _eyeAvatar;
        private EyeTrackingBoneActuation _eyeActuation;

        // The eye component of the avatar that is worn, looked up again only when the avatar changes (the rows read it every frame).
        private EyeTrackingBoneActuation Actuation()
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            BasisAvatar avatar = player != null ? player.BasisAvatar : null;
            if (avatar != _eyeAvatar || (avatar != null && _eyeActuation == null))
            {
                _eyeAvatar = avatar;
                _eyeActuation = avatar != null ? avatar.GetComponentInChildren<EyeTrackingBoneActuation>(true) : null;
            }
            return _eyeActuation;
        }

        private void BuildTracking()
        {
            _faceTracking.Parent = Tracking;
            _eyeTracking.Parent = Tracking;
            _eyePosition.Parent = Tracking;
            _rotationLimits.Parent = _eyeTracking;

            Register(Tracking, FreehandLayout.Settings, new[]
            {
                OpenRow("face", T_FaceTrackingSub, _faceTracking),
                OpenRow("eyes", T_EyeTrackingSub, _eyeTracking),
                OpenRow("eye-position", T_EyePositionSub, _eyePosition),
            });

            Register(_faceTracking, FreehandLayout.Settings, new[]
            {
                BindingRow("auto-face", T_AutoFace, BasisSettingsDefaults.AutoDetectFaceTracking),
                BindingRow("idle-expressions", T_IdleExpr, BasisSettingsDefaults.IdleFaceExpressions),
            });

            FreehandOwnMenu lookRange = MappedSlider("/eyes/look-range", T_LookRange, _eyeTracking,
                () => BasisSettingsDefaults.EyeMaxLookAngleOverrideDegrees.RawValue,
                v => BasisSettingsDefaults.EyeMaxLookAngleOverrideDegrees.SetValue(v),
                () => BasisLocalEyeDriverData.MinUserLookAngle, () => BasisLocalEyeDriverData.MaxUserLookAngle,
                () => BasisSettingsDefaults.EyeMaxLookAngleOverrideDegrees.ResetToDefault());
            Register(_eyeTracking, FreehandLayout.Settings, new[]
            {
                BindingRow("auto-eyes", T_AutoEye, BasisSettingsDefaults.AutoDetectEyeTracking),
                BindingRow("look-range-override", T_LookRangeOverride, BasisSettingsDefaults.EyeMaxLookAngleOverride),
                SliderRow("look-range", T_LookRange, lookRange),
                OpenRow("rotation-limits", T_OverrideLimitsSub, _rotationLimits),
            });

            FreehandOwnMenu limitX = EyeSlider("limit-x", T_LimitX, a => a.RuntimeMaxAngleXDeg, (a, v) => a.RuntimeMaxAngleXDeg = v, () => 0f, () => EyeTrackingBoneActuation.MaxAngleLimitDeg, a => a.RuntimeMaxAngleXDeg = EyeTrackingBoneActuation.MaxAngleLimitDeg);
            FreehandOwnMenu limitY = EyeSlider("limit-y", T_LimitY, a => a.RuntimeMaxAngleYDeg, (a, v) => a.RuntimeMaxAngleYDeg = v, () => 0f, () => EyeTrackingBoneActuation.MaxAngleLimitDeg, a => a.RuntimeMaxAngleYDeg = EyeTrackingBoneActuation.MaxAngleLimitDeg);
            FreehandOwnMenu gainX = EyeSlider("gain-x", T_GainX, a => a.RuntimeMultiplyX, (a, v) => a.RuntimeMultiplyX = v, () => 0f, () => Mathf.Max(2f, Actuation() != null ? Actuation().DefaultMultiplyX : 2f), a => a.RuntimeMultiplyX = a.DefaultMultiplyX);
            FreehandOwnMenu gainY = EyeSlider("gain-y", T_GainY, a => a.RuntimeMultiplyY, (a, v) => a.RuntimeMultiplyY = v, () => 0f, () => Mathf.Max(2f, Actuation() != null ? Actuation().DefaultMultiplyY : 2f), a => a.RuntimeMultiplyY = a.DefaultMultiplyY);
            FreehandOwnMenu convergence = EyeSlider("convergence", T_Convergence, a => a.RuntimeConvergence, (a, v) => a.RuntimeConvergence = v, () => 0f, () => EyeTrackingBoneActuation.MaxConvergence, a => a.RuntimeConvergence = 1f);
            FreehandOwnMenu offsetX = EyeSlider("offset-x", T_OffsetX, a => a.RuntimeOffsetXDeg, (a, v) => a.RuntimeOffsetXDeg = v, () => -EyeTrackingBoneActuation.MaxOffsetDeg, () => EyeTrackingBoneActuation.MaxOffsetDeg, a => a.RuntimeOffsetXDeg = 0f);
            FreehandOwnMenu offsetY = EyeSlider("offset-y", T_OffsetY, a => a.RuntimeOffsetYDeg, (a, v) => a.RuntimeOffsetYDeg = v, () => -EyeTrackingBoneActuation.MaxOffsetDeg, () => EyeTrackingBoneActuation.MaxOffsetDeg, a => a.RuntimeOffsetYDeg = 0f);
            Register(_rotationLimits, FreehandLayout.Settings, new[]
            {
                ToggleRow("override", T_OverrideLimits, () => Actuation() != null && Actuation().RuntimeOverrideEnabled, v => { if (Actuation() != null) Actuation().RuntimeOverrideEnabled = v; }, () => { if (Actuation() != null) Actuation().RuntimeOverrideEnabled = false; }),
                SliderRow("limit-x", T_LimitX, limitX),
                SliderRow("limit-y", T_LimitY, limitY),
                SliderRow("gain-x", T_GainX, gainX),
                SliderRow("gain-y", T_GainY, gainY),
                SliderRow("convergence", T_Convergence, convergence),
                SliderRow("offset-x", T_OffsetX, offsetX),
                SliderRow("offset-y", T_OffsetY, offsetY),
                ActionRow("reset-eyes", T_ResetEye, ResetEyeTracking),
            });

            FreehandOwnMenu height = MappedSlider("/eye-position/height", T_EyeHeight, _eyePosition,
                () => BasisPerAvatarEyeOffset.Current.x,
                v => { if (BasisPerAvatarEyeOffset.CanEditCurrent()) BasisPerAvatarEyeOffset.SetForCurrentAvatar(new Vector2(v, BasisPerAvatarEyeOffset.Current.y)); },
                () => BasisPerAvatarEyeOffset.MinHeight, () => BasisPerAvatarEyeOffset.MaxHeight,
                () => { if (BasisPerAvatarEyeOffset.CanEditCurrent()) BasisPerAvatarEyeOffset.SetForCurrentAvatar(new Vector2(0f, BasisPerAvatarEyeOffset.Current.y)); });
            FreehandOwnMenu forward = MappedSlider("/eye-position/forward", T_EyeForward, _eyePosition,
                () => BasisPerAvatarEyeOffset.Current.y,
                v => { if (BasisPerAvatarEyeOffset.CanEditCurrent()) BasisPerAvatarEyeOffset.SetForCurrentAvatar(new Vector2(BasisPerAvatarEyeOffset.Current.x, v)); },
                () => BasisPerAvatarEyeOffset.MinForward, () => BasisPerAvatarEyeOffset.MaxForward,
                () => { if (BasisPerAvatarEyeOffset.CanEditCurrent()) BasisPerAvatarEyeOffset.SetForCurrentAvatar(new Vector2(BasisPerAvatarEyeOffset.Current.x, 0f)); });
            Register(_eyePosition, FreehandLayout.Settings, new[]
            {
                ToggleRow("gizmo", T_EyeGizmo, () => BasisEyePositionGizmo.Show, v => BasisEyePositionGizmo.SetShow(v), () => BasisEyePositionGizmo.SetShow(false)),
                SliderRow("height", T_EyeHeight, height),
                SliderRow("forward", T_EyeForward, forward),
                ActionRow("reset-eye-position", T_EyeReset, () => { if (BasisPerAvatarEyeOffset.CanEditCurrent()) BasisPerAvatarEyeOffset.ClearForCurrentAvatar(); }),
            });

            Array.Resize(ref _all, _all.Length + 1);
            _all[_all.Length - 1] = Tracking;
            BuildConfirmReset();
            AddOwn(_faceTracking);
            AddOwn(_eyeTracking);
            AddOwn(_eyePosition);
            AddOwn(_rotationLimits);
            AddOwn(lookRange);
            AddOwn(limitX);
            AddOwn(limitY);
            AddOwn(gainX);
            AddOwn(gainY);
            AddOwn(convergence);
            AddOwn(offsetX);
            AddOwn(offsetY);
            AddOwn(height);
            AddOwn(forward);
        }

        // The "Reset to default?" page: the question, then Yes and No. It is opened by FreehandSliderWidget.ResetPress with the reset to do in _resetPending of the hand.
        private readonly FreehandOwnMenu _confirmReset = new FreehandOwnMenu { Key = KeyTracking + "/reset-to-default", TitleText = T_ResetAsk };

        private void BuildConfirmReset()
        {
            FreehandOwnItem question = new FreehandOwnItem { Text = T_ResetAsk };
            FreehandOwnItem yes = new FreehandOwnItem
            {
                Text = T_ShareYes,
                Activate = (h, i) =>
                {
                    System.Action reset = _menu._slider._resetPending[h];
                    _menu._slider._resetPending[h] = null;
                    if (reset != null) reset();
                    _menu._nav.GoBack(h);
                    return true;
                },
            };
            FreehandOwnItem no = new FreehandOwnItem
            {
                Text = T_ShareNo,
                Activate = (h, i) =>
                {
                    _menu._slider._resetPending[h] = null;
                    _menu._nav.GoBack(h);
                    return true;
                },
            };
            Register(_confirmReset, FreehandLayout.Vertical, new[] { Item("question", question, FlagNoClick), Item("yes", yes), Item("no", no) });
            AddOwn(_confirmReset);
        }

        internal void OpenConfirmReset(int hand, int slot)
        {
            Open(hand, _confirmReset, slot);
        }

        private void AddOwn(FreehandOwnMenu own)
        {
            Array.Resize(ref _all, _all.Length + 1);
            _all[_all.Length - 1] = own;
        }

        // Rotation limits > Reset: the override goes off and every value goes back to what the avatar authored.
        private void ResetEyeTracking()
        {
            EyeTrackingBoneActuation a = Actuation();
            if (a == null) return;
            a.RuntimeOverrideEnabled = false;
            a.RuntimeMaxAngleXDeg = EyeTrackingBoneActuation.MaxAngleLimitDeg;
            a.RuntimeMaxAngleYDeg = EyeTrackingBoneActuation.MaxAngleLimitDeg;
            a.RuntimeMultiplyX = a.DefaultMultiplyX;
            a.RuntimeMultiplyY = a.DefaultMultiplyY;
            a.RuntimeConvergence = 1f;
            a.RuntimeOffsetXDeg = 0f;
            a.RuntimeOffsetYDeg = 0f;
        }

        // ---- rows ----

        // A row that opens a page: centred, its label has the arrow.
        private static FreehandItemSpec OpenRow(string id, int subKey, FreehandOwnMenu opens)
        {
            return Item(id, new FreehandOwnItem { Text = subKey, Opens = opens }, FlagCenter);
        }

        // A row with ON / OFF that a click flips.
        // (reset: what the thumbstick click / the middle mouse button does on it after the Reset to default? page is answered Yes)
        private FreehandItemSpec ToggleRow(string id, int textKey, Func<bool> get, Action<bool> set, Action reset)
        {
            FreehandOwnItem row = new FreehandOwnItem { Text = textKey, Reset = reset };
            row.Value = (h, i) => T(get() ? T_On : T_Off);
            row.ValueKey = (h, i) => get() ? T_On : T_Off;
            row.Activate = (h, i) =>
            {
                set(!get());
                return true;
            };
            return Item(id, row);
        }

        private FreehandItemSpec BindingRow(string id, int textKey, global::Basis.BasisSettingsBinding<bool> binding)
        {
            return ToggleRow(id, textKey, () => binding.RawValue, v => binding.SetValue(v), () => binding.ResetToDefault());
        }

        // A row that does something when it is clicked (no value).
        private static FreehandItemSpec ActionRow(string id, int textKey, Action act)
        {
            return Item(id, new FreehandOwnItem
            {
                Text = textKey,
                Activate = (h, i) =>
                {
                    act();
                    return true;
                },
            }, FlagCenter);
        }

        // A row with the percentage of a value's range, which opens the slider page of the value.
        private FreehandItemSpec SliderRow(string id, int textKey, FreehandOwnMenu slider)
        {
            return Item(id, new FreehandOwnItem
            {
                Text = textKey,
                Value = (h, i) => _menu._strings.Join(_menu._strings.Percent(slider.Slider.Get()), SubIcon),
                Opens = slider,
            });
        }

        // ---- slider pages ----

        // A slider page for a value between two numbers: the page's 0-100 is the place of the value in that range.
        private FreehandOwnMenu MappedSlider(string key, int title, FreehandOwnMenu parent, Func<float> get, Action<float> set, Func<float> min, Func<float> max, Action reset)
        {
            FreehandOwnMenu own = new FreehandOwnMenu { Key = KeyTracking + key, TitleText = title, Parent = parent };
            own.Slider = new FreehandOwnSlider
            {
                Get = () =>
                {
                    float lo = min();
                    float hi = max();
                    return hi > lo ? Mathf.RoundToInt(Mathf.Clamp01((get() - lo) / (hi - lo)) * 100f) : 0;
                },
                Set = v =>
                {
                    float lo = min();
                    float hi = max();
                    set(lo + (hi - lo) * Mathf.Clamp(v, 0, 100) / 100f);
                },
                Reset = reset,
            };
            FreehandItemSpec value = Item("value", new FreehandOwnItem
            {
                Label = (h, i) => _menu._strings.Percent(_menu._slider.SliderPercent(h)),
                TextKey = (h, i) => -1,
            }, FlagNoClick);
            Register(own, FreehandLayout.Horizontal, new[] { value });
            return own;
        }

        // A slider page for a value of the avatar's eye component; it does nothing while the avatar has none.
        private FreehandOwnMenu EyeSlider(string key, int title, Func<EyeTrackingBoneActuation, float> get, Action<EyeTrackingBoneActuation, float> set, Func<float> min, Func<float> max, Action<EyeTrackingBoneActuation> reset)
        {
            return MappedSlider("/eyes/rotation-limits/" + key, title, _rotationLimits,
                () => Actuation() != null ? get(Actuation()) : min(),
                v =>
                {
                    EyeTrackingBoneActuation a = Actuation();
                    if (a != null) set(a, v);
                },
                min, max,
                () =>
                {
                    EyeTrackingBoneActuation a = Actuation();
                    if (a != null) reset(a);
                });
        }
    }
}
