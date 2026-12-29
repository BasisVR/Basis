using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using UnityEngine;

namespace Basis.BasisUI
{
    public class PanelSelectionGroup : PanelDataComponent<int>
    {

        public RectTransform TabButtonParent;
        public List<PanelButton> SelectionButtons = new();

        private int _previousValue = -1;

        protected override void ApplyValue()
        {
            base.ApplyValue();
            for (int i = 0; i < SelectionButtons.Count; i++)
            {
                if (SelectionButtons[i]) SelectionButtons[i].ButtonStyling.ShowIndicator(i == Value);
            }

            AnimateTabSelection();
        }

        private void AnimateTabSelection()
        {
            if (!Application.isPlaying) return;
            if (Value == _previousValue) return;
            if (Value < 0 || Value >= SelectionButtons.Count) return;

            // Only animate after initial setup
            int previous = _previousValue;
            bool isFirstSelection = previous == -1;
            _previousValue = Value;
            if (isFirstSelection) return;

            PanelButton selected = SelectionButtons[Value];
            if (selected == null) return;

            if (previous < SelectionButtons.Count && SelectionButtons[previous] != null) PanelMarker.Slide(SelectionButtons[previous], selected);
        }

        public void AddTab(string tabName, Action onSelected)
        {
            PanelButton tabButton = PanelButton.CreateNew(TabButtonParent);
            SelectionButtons.Add(tabButton);

            tabButton.Descriptor.SetTitle(tabName);
            tabButton.OnClicked += onSelected;
            tabButton.OnClicked += () => OnTabSelected(tabButton);

            ApplyValue();
        }

        protected virtual void OnTabSelected(PanelButton tab)
        {
            SetValue(SelectionButtons.IndexOf(tab));
        }
    }
}
