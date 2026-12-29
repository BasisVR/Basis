using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Basis.BasisUI
{
    public class DialogBox<T>
    {
        private TaskCompletionSource<T> _tcs;
        private PanelElementDescriptor _background;
        private PanelElementDescriptor _descriptor;

        public PanelElementDescriptor Descriptor => _descriptor;
        public PanelElementDescriptor Background => _background;

        public bool IsBusy = false;

        // Notification-center metadata, captured at Create time so a dialog that is
        // torn down before it resolves can still be noted (and optionally re-opened).
        private bool _completed;
        private string _title;
        private string _description;
        private string _icon;
        private Action _reopen;
        private BasisNotificationCategory _category;

        private DialogBox() { }

        public static DialogBox<T> Create(
            BasisMenuPanel panel,
            Vector2 size,
            string title = null,
            string description = null,
            string icon = null,
            bool strongerOverlay = false,
            Action reopen = null,
            BasisNotificationCategory category = BasisNotificationCategory.Content
        )
        {
            DialogBox<T> box = new DialogBox<T>
            {
                _title = title,
                _description = description,
                _icon = icon,
                _reopen = reopen,
                _category = category,
                _tcs = new TaskCompletionSource<T>(),
            };

            if (panel == null || panel.IsReleased)
            {
                box.NoteUncreatable();
                return box;
            }

            box._background = PanelElementDescriptor.CreateNew(
                strongerOverlay ? PanelElementDescriptor.ElementStyles.OverlayLessOpacity : PanelElementDescriptor.ElementStyles.Overlay,
                panel);

            if (box._background != null)
            {
                box._descriptor = PanelElementDescriptor.CreateNew(
                    PanelElementDescriptor.ElementStyles.LibraryEntryOverlay,
                    box._background);
            }

            if (box._background == null || box._descriptor == null)
            {
                box.NoteUncreatable();
                return box;
            }

            box._descriptor.rectTransform.localPosition = Vector3.zero;
            box._descriptor.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            box._descriptor.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            box._descriptor.rectTransform.anchoredPosition = Vector2.zero;
            box._descriptor.SetSize(size);

            if (!string.IsNullOrEmpty(title))
                box._descriptor.SetTitle(title);

            if (!string.IsNullOrEmpty(description))
                box._descriptor.SetDescription(description);

            if (icon != null)
                box._descriptor.SetIcon(icon);

            // If the overlay is destroyed without CloseWithResult (e.g. the parent
            // panel is released by a tab switch), complete the awaiting task and route
            // the dialog to the notification center instead of leaking the Task forever.
            DialogBoxReleaseWatcher watcher = box._background.gameObject.AddComponent<DialogBoxReleaseWatcher>();
            watcher.OnDestroyed = box.HandlePopped;

            BasisPanelInputDelay.Arm(box._background.gameObject);
            Basis.Scripts.UI.BasisExactClick.Mark(box._background);

            return box;
        }

        /// <summary>The window is as high as what is in it from now on, instead of the height it was made with.</summary>
        public void FitHeight()
        {
            if (_descriptor == null)
            {
                return;
            }
            _descriptor.Layout.minHeight = -1f;
            _descriptor.Layout.preferredHeight = -1f;
            _descriptor.ForceRebuild();
        }

        public Task<T> WaitAsync()
        {
            return _tcs.Task;
        }

        public void CloseWithResult(T result)
        {
            _completed = true;

            if (_descriptor != null)
            {
                UnityEngine.Object.Destroy(_descriptor.gameObject);
                _descriptor = null;
            }

            if (_background != null)
            {
                UnityEngine.Object.Destroy(_background.gameObject);
                _background = null;
            }

            _tcs?.TrySetResult(result);
        }

        public void Cancel(T fallbackValue = default)
        {
            CloseWithResult(fallbackValue);
        }

        /// <summary>
        /// Called by the overlay's release watcher when it is destroyed without an
        /// explicit result. Notes the dialog in the notification center — re-openable
        /// when a reopen factory was supplied, otherwise logged as dismissed history —
        /// and completes the awaiting task so callers never hang.
        /// </summary>
        private void HandlePopped()
        {
            if (_completed) return;
            NoteToNotificationCenter();
            _tcs?.TrySetResult(default);
        }

        private void NoteUncreatable()
        {
            if (_descriptor != null)
            {
                UnityEngine.Object.Destroy(_descriptor.gameObject);
                _descriptor = null;
            }

            if (_background != null)
            {
                UnityEngine.Object.Destroy(_background.gameObject);
                _background = null;
            }

            NoteToNotificationCenter();
            _tcs?.TrySetResult(default);
        }

        private void NoteToNotificationCenter()
        {
            if (_completed) return;
            _completed = true;

            string title = string.IsNullOrEmpty(_title)
                ? BasisLocalization.Get("notifications.dialog.generic")
                : _title;
            string icon = _icon ?? AddressableAssets.Sprites.Information;

            if (_reopen != null)
            {
                BasisNotificationCenter.AddPending(title, _description, icon, _reopen, category: _category);
            }
            else
            {
                BasisNotificationCenter.LogResolved(title, _description, icon, BasisNotificationStatus.Dismissed, _category);
            }
        }
    }
}
