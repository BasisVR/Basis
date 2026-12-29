using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Basis.BasisUI
{
    public class PanelTabGroup : PanelSelectionGroup
    {

        public List<PanelTabPage> Pages = new();
        public RectTransform ExtrasContainer;

        public static class TabGroupStyles
        {
            public static string Vertical =>
                "Packages/com.basis.sdk/Prefabs/Panel Elements/Tab Group Vertical.prefab";
            public static string Horizontal =>
                "Packages/com.basis.sdk/Prefabs/Panel Elements/Tab Group Horizontal.prefab";

            public static string HorizontalNoBackground => "Packages/com.basis.sdk/Prefabs/Panel Elements/Tab Group Horizontal - No Background.prefab";
            public static string VerticalNoBackground => "Packages/com.basis.sdk/Prefabs/Panel Elements/Tab Group Vertical - No Background.prefab";
            public static string VerticalStackedNoBackground => "Packages/com.basis.sdk/Prefabs/Panel Elements/Tab Group Vertical Stacked - No Background Variant.prefab";
            public static string HorizontalStackedNoBackground => "Packages/com.basis.sdk/Prefabs/Panel Elements/Tab Group Horizontal Stacked - No Background Variant.prefab";
        }


        public static PanelTabGroup CreateNew(Component parent, LayoutDirection direction)
        {
            switch (direction)
            {
                default:
                case LayoutDirection.Vertical:
                    return CreateNew<PanelTabGroup>(TabGroupStyles.Vertical, parent);
                case LayoutDirection.Horizontal:
                    return CreateNew<PanelTabGroup>(TabGroupStyles.Horizontal, parent);
                case LayoutDirection.HorizontalNoBackground:
                    return CreateNew<PanelTabGroup>(TabGroupStyles.HorizontalNoBackground, parent);
                case LayoutDirection.VerticalNoBackground:
                    return CreateNew<PanelTabGroup>(TabGroupStyles.VerticalNoBackground, parent);
            }
        }

        public static PanelTabGroup CreateNew(string style, Component parent)
            => CreateNew<PanelTabGroup>(style, parent);


        private int _shown = -1;

        protected override void ApplyValue()
        {
            base.ApplyValue();

            Vector2 side = SideOf(Value, _shown);
            _shown = Value;
            for (int i = 0; i < Pages.Count; i++)
            {
                if (Pages[i]) Pages[i].ShowPage(i == Value, side);
            }
        }

        /// <summary>Which way a tab lies from another one, so that its page comes in from there.</summary>
        private Vector2 SideOf(int tab, int from)
        {
            if (tab < 0 || from < 0 || tab >= SelectionButtons.Count || from >= SelectionButtons.Count || !SelectionButtons[tab] || !SelectionButtons[from])
            {
                return Vector2.zero;
            }
            return ((Vector2)(SelectionButtons[tab].transform.localPosition - SelectionButtons[from].transform.localPosition)).normalized;
        }

        /// <summary>
        /// Adds a tab to the group. The onSelected action is called when the tab is selected, and the page is the content that will be shown when the tab is selected.
        /// </summary>
        public void AddTab(string tabName, Action onSelected, PanelTabPage page)
        {
            PanelButton tabButton = PanelButton.CreateNew(PanelButton.ButtonStyles.Tab, TabButtonParent);

            SelectionButtons.Add(tabButton);

            tabButton.Descriptor.SetTitle(tabName);
            tabButton.OnClicked += onSelected;
            tabButton.OnClicked += () => OnTabSelected(tabButton);

            Pages.Add(page);
            ApplyValue();
        }

        /// <summary>
        /// Adds a tab to the group. The onSelected action is called when the tab is selected, and the page is the content that will be shown when the tab is selected. The tab also has an icon that can be set via an addressable asset reference.
        /// </summary>>
        public void AddTab(string tabName, string iconAddress, Action onSelected, PanelTabPage page)
        {
            PanelButton tabButton = PanelButton.CreateNew(PanelButton.ButtonStyles.Tab, TabButtonParent);

            SelectionButtons.Add(tabButton);

            tabButton.Descriptor.SetTitle(tabName);
            tabButton.Descriptor.SetIcon(iconAddress);
            tabButton.OnClicked += onSelected;
            tabButton.OnClicked += () => OnTabSelected(tabButton);

            Pages.Add(page);
            ApplyValue();
        }

        public PanelButton AddExtraAction(string actionName, Action onClicked)
        {
            PanelButton actionButton = PanelButton.CreateNew(ExtrasContainer);
            actionButton.Descriptor.SetTitle(actionName);
            actionButton.OnClicked += onClicked;
            return actionButton;
        }

        public PanelButton AddExtraAction(string actionName, Action onClicked, Vector2 size)
        {
            PanelButton actionButton = PanelButton.CreateNew(ExtrasContainer);
            actionButton.SetSize(size);
            actionButton.Descriptor.SetTitle(actionName);
            actionButton.OnClicked += onClicked;
            return actionButton;
        }
    }
}
