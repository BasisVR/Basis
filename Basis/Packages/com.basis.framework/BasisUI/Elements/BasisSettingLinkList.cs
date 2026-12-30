using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// Links side by side, in as many lines as they need. The first few are shown and the rest waits behind "More". It keeps the height it
    /// had once, so what stands below it stays where it is when the links change.
    /// </summary>
    public sealed class BasisSettingLinkList : LayoutGroup
    {
        public readonly struct Target
        {
            public readonly string Name;
            public readonly string Path;
            public readonly Action Go;

            public Target(string name, string path, Action go)
            {
                Name = name;
                Path = path;
                Go = go;
            }
        }

        private const float LinkHeight = 40f, Gap = 28f, Side = 24f;

        private readonly List<Target> _targets = new();
        private readonly List<BasisSettingLink> _links = new();
        private BasisSettingLink _more;
        private TMP_Text _reference;
        private Action _resized;
        private int _listed;
        private bool _all;
        private float _tallest;
        private float _tallestWidth;

        public int Count { get; private set; }
        public BasisSettingLink this[int index] => _links[index];
        public BasisSettingLink More => _more != null && _more.gameObject.activeSelf ? _more : null;

        public static BasisSettingLinkList Create(RectTransform parent, TMP_Text reference, int listed, Action resized)
        {
            GameObject created = new GameObject("Links", typeof(RectTransform));
            created.layer = parent.gameObject.layer;
            created.transform.SetParent(parent, false);
            BasisSettingLinkList list = created.AddComponent<BasisSettingLinkList>();
            list._reference = reference;
            list._listed = listed;
            list._resized = resized;
            created.SetActive(false);
            return list;
        }

        /// <summary>Shows these. <paramref name="same"/> says they are about the same thing as before, and then "More" stays open.</summary>
        public void Show(List<Target> targets, bool same)
        {
            _all &= same;
            _targets.Clear();
            _targets.AddRange(targets);
            if (_targets.Count > 0)
            {
                gameObject.SetActive(true);
            }
            Fill();
        }

        private void Fill()
        {
            Count = _all || _targets.Count <= _listed + 1 ? _targets.Count : _listed;
            while (_links.Count < Count)
            {
                BasisSettingLink link = BasisSettingLink.Create(rectTransform, _reference, 1f, LinkHeight);
                link.transform.SetSiblingIndex(_links.Count);
                _links.Add(link);
            }
            for (int index = 0; index < _links.Count; index++)
            {
                _links[index].gameObject.SetActive(index < Count);
                if (index < Count)
                {
                    _links[index].Lead(_targets[index].Name, _targets[index].Path, _targets[index].Go);
                }
            }

            bool more = Count < _targets.Count;
            if (more && _more == null)
            {
                _more = BasisSettingLink.Create(rectTransform, _reference, 1f, LinkHeight);
                _more.Lead(BasisLocalization.Get("camera.sliders.more"), null, ShowAll);
            }
            if (_more != null)
            {
                _more.gameObject.SetActive(more);
            }
            SetDirty();
        }

        private void ShowAll()
        {
            _all = true;
            Fill();
            _resized?.Invoke();
        }

        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal();
            SetLayoutInputForAxis(0f, float.PositiveInfinity, 0f, 1f, 0);
        }

        public override void CalculateLayoutInputVertical()
        {
            float width = rectTransform.rect.width;
            if (!Mathf.Approximately(width, _tallestWidth))
            {
                _tallestWidth = width;
                _tallest = 0f;
            }
            _tallest = Mathf.Max(_tallest, Place(-1));
            SetLayoutInputForAxis(_tallest, float.PositiveInfinity, _tallest, 0f, 1);
        }

        public override void SetLayoutHorizontal() => Place(0);
        public override void SetLayoutVertical() => Place(1);

        private float Place(int axis)
        {
            float room = Mathf.Max(0f, rectTransform.rect.width - Side * 2f), x = 0f, y = 0f;
            for (int index = 0; index < rectChildren.Count; index++)
            {
                RectTransform child = rectChildren[index];
                float width = Mathf.Min(room, Mathf.Ceil(LayoutUtility.GetPreferredWidth(child)));
                if (x > 0f && x + width > room)
                {
                    x = 0f;
                    y += LinkHeight;
                }
                if (axis == 0)
                {
                    SetChildAlongAxis(child, 0, Side + x, width);
                }
                else if (axis == 1)
                {
                    SetChildAlongAxis(child, 1, y, LinkHeight);
                }
                x += width + Gap;
            }
            return rectChildren.Count > 0 ? y + LinkHeight : 0f;
        }
    }
}
