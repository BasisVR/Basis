using Basis.Scripts.Networking;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI
{
    internal sealed partial class AdminPage
    {
        // ---- Groups and the people in them ----

        private static BasisNetworkModeration.PermissionSnapshot Snapshot => BasisNetworkModeration.LastPermissionSnapshot;

        private void BuildPermissions()
        {
            AddSection(_content, "permissions", "menu.individualPlayer.permissions", Needs(View), parts =>
            {
                RectTransform row = ButtonRow(parts, "RefreshRow", View);
                PlayerModerationTools.RowButton(row, "settings.permissions.refresh", "settings.permissions.refresh.tooltip", BasisNetworkModeration.RequestPermissions);

                Section groups = AddSection(parts, "permissions.groups", "menu.individualPlayer.groups", Needs(View), BuildGroups, false, false, "settings.permissions.adminActions");
                ShowState(groups, () => Snapshot != null ? Snapshot.Groups.Count.ToString() : string.Empty);
                Section people = AddSection(parts, "permissions.people", K + "section.people", Needs(View), BuildPeople, false, false, "settings.permissions.users", "settings.permissions.adminActions");
                ShowState(people, () => Snapshot != null ? Snapshot.Users.Count.ToString() : string.Empty);
            }, true);
        }

        /// <summary>Every change is followed by a fresh look at what the server made of it.</summary>
        private static void Change(Action send)
        {
            send();
            BasisNetworkModeration.RequestPermissions();
        }

        private static bool Filled(params string[] texts) => !Array.Exists(texts, string.IsNullOrWhiteSpace);

        /// <summary>A list whose first entry stands for nothing picked.</summary>
        private PanelDropdown ListRow(RectTransform rows, string titleKey, string tooltipKey, string node, Func<IEnumerable<string>> entries, string last = null, string lastKey = null)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(rows);
            dropdown.ExcludeFromShare = true;
            dropdown.Descriptor.SetTitle(Get(titleKey));
            dropdown.Descriptor.SetTooltip(Get(tooltipKey));
            _gates.Add(new Gate { Object = dropdown.gameObject, Node = node });
            Listed shown = null;
            void List()
            {
                if (dropdown == null)
                {
                    return;
                }
                List<string> values = new() { string.Empty }, labels = new() { Get(K + "pick") };
                foreach (string entry in entries())
                {
                    values.Add(entry);
                    labels.Add(entry);
                }
                if (last != null)
                {
                    values.Add(last);
                    labels.Add(Get(lastKey));
                }
                Assign(dropdown, values, labels, ref shown);
            }
            List();
            _refreshes.Add(List);
            return dropdown;
        }

        private static IEnumerable<string> GroupNames()
        {
            List<string> names = new();
            if (Snapshot != null)
            {
                foreach (var group in Snapshot.Groups)
                {
                    names.Add(group.Name);
                }
            }
            return names;
        }

        private static IEnumerable<string> UserUuids()
        {
            List<string> uuids = new();
            if (Snapshot != null)
            {
                foreach (var user in Snapshot.Users)
                {
                    uuids.Add(user.Uuid);
                }
            }
            return uuids;
        }

        /// <summary>The permissions worth offering: the usual ones and every other the server has in use.</summary>
        private static IEnumerable<string> Nodes()
        {
            List<string> nodes = new(PlayerModerationTools.GrantableNodes);
            if (Snapshot != null)
            {
                foreach (var group in Snapshot.Groups)
                {
                    foreach (string node in group.Nodes)
                    {
                        if (!nodes.Contains(node))
                        {
                            nodes.Add(node);
                        }
                    }
                }
            }
            return nodes;
        }

        private static string Listing(IReadOnlyCollection<string> texts, string noneKey) => texts.Count > 0 ? string.Join(", ", texts) : Get(noneKey);

        private static PanelElementDescriptor Card(RectTransform rows)
        {
            PanelElementDescriptor card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, rows);
            card.DisableRichText();
            return card;
        }

        /// <summary>Shows a card, or takes it away with an empty text.</summary>
        private void Fill(PanelElementDescriptor card, string title, string text)
        {
            bool shown = !string.IsNullOrEmpty(text);
            if (card.gameObject.activeSelf == shown && card.Title == title && card.Description == text)
            {
                return;
            }
            card.SetTitle(title);
            card.SetDescription(text);
            card.SetActive(shown);
            PanelElementDescriptor.RebuildLayoutChain((RectTransform)card.transform, _content);
        }

        private void BuildGroups(RectTransform rows)
        {
            PanelDropdown group = ListRow(rows, K + "group", "settings.permissions.nodeGroup.tooltip", View, GroupNames);
            group.Descriptor.AddSearchWords("settings.permissions.nodeGroup", "settings.permissions.childGroup");
            PanelElementDescriptor card = Card(rows);
            void ShowGroup()
            {
                if (card == null)
                {
                    return;
                }
                string text = string.Empty;
                if (Snapshot != null)
                {
                    foreach (var entry in Snapshot.Groups)
                    {
                        if (entry.Name == group.Value)
                        {
                            text = BasisLocalization.Get("settings.perm.groupEntry", Listing(entry.Nodes, "settings.perm.none"), Listing(entry.Parents, "settings.perm.none"));
                        }
                    }
                }
                Fill(card, group.Value, text);
            }
            ShowGroup();
            _refreshes.Add(ShowGroup);
            group.OnValueChanged += _ => ShowGroup();

            PanelDropdown node = ListRow(rows, "menu.individualPlayer.permissionNode", "menu.individualPlayer.permissionNode.tooltip", Edit, Nodes, Typed, "menu.individualPlayer.customNode");
            PanelTextField custom = PlayerModerationTools.TextField(rows, "menu.individualPlayer.customNode", "menu.individualPlayer.permissionNode.tooltip");
            custom.Descriptor.SearchStandIn = node.Descriptor;
            _gates.Add(new Gate { Object = custom.gameObject, Node = Edit, When = () => node.Value == Typed });
            node.OnValueChanged += _ =>
            {
                ApplyGates();
                PanelElementDescriptor.RebuildLayoutChain(rows, _content);
            };
            void SetNode(bool add)
            {
                string picked = node.Value == Typed ? custom.Value : node.Value;
                if (Filled(group.Value, picked))
                {
                    Change(() => BasisNetworkModeration.SetGroupNode(group.Value, picked.Trim(), add));
                }
            }
            RectTransform nodeRow = ButtonRow(rows, "NodeRow", Edit);
            PlayerModerationTools.RowButton(nodeRow, "settings.permissions.addNodeToGroup", "settings.permissions.addNodeToGroup.tooltip", () => SetNode(true));
            PlayerModerationTools.RowButton(nodeRow, "settings.permissions.removeNodeFromGroup", "settings.permissions.removeNodeFromGroup.tooltip", () => SetNode(false));

            PanelDropdown parent = ListRow(rows, "settings.permissions.parentGroup", "settings.permissions.parentGroup.tooltip", Edit, GroupNames);
            void SetParent(bool add)
            {
                if (Filled(group.Value, parent.Value))
                {
                    Change(() => BasisNetworkModeration.SetGroupParent(group.Value, parent.Value, add));
                }
            }
            RectTransform parentRow = ButtonRow(rows, "ParentRow", Edit);
            PlayerModerationTools.RowButton(parentRow, "settings.permissions.addParentToGroup", "settings.permissions.addParentToGroup.tooltip", () => SetParent(true));
            PlayerModerationTools.RowButton(parentRow, "settings.permissions.removeParentFromGroup", "settings.permissions.removeParentFromGroup.tooltip", () => SetParent(false));

            PanelTextField name = PlayerModerationTools.TextField(rows, K + "newGroup", K + "newGroup.tooltip");
            name.Descriptor.AddSearchWords("menu.individualPlayer.groupName");
            _gates.Add(new Gate { Object = name.gameObject, Node = Edit });
            RectTransform groupRow = ButtonRow(rows, "GroupRow", Edit);
            PlayerModerationTools.RowButton(groupRow, "settings.permissions.createGroup", "settings.permissions.createGroup.tooltip", () =>
            {
                if (Filled(name.Value))
                {
                    string created = name.Value.Trim();
                    Change(() => BasisNetworkModeration.CreateGroup(created));
                }
            });
            PlayerModerationTools.RowButton(groupRow, "settings.permissions.deleteGroup", K + "deleteGroup.tooltip", () =>
            {
                string gone = group.Value;
                if (Filled(gone))
                {
                    Confirm("settings.permissions.deleteGroup.title", BasisLocalization.Get("settings.permissions.deleteGroup.confirm", gone), "library.delete",
                        () => Change(() => BasisNetworkModeration.DeleteGroup(gone)), destructive: true);
                }
            });
        }

        private void BuildPeople(RectTransform rows)
        {
            Func<string> person = null;
            PanelElementDescriptor card = null;
            void ShowPerson()
            {
                if (card == null || person == null)
                {
                    return;
                }
                string uuid = person(), text = string.Empty;
                if (Snapshot != null && Filled(uuid))
                {
                    text = BasisLocalization.Get("settings.perm.userEntry", Get("settings.perm.default"), Get("settings.perm.none"));
                    foreach (var user in Snapshot.Users)
                    {
                        if (user.Uuid == uuid.Trim())
                        {
                            text = BasisLocalization.Get("settings.perm.userEntry", Listing(user.Groups, "settings.perm.default"), Listing(user.Nodes, "settings.perm.none"));
                        }
                    }
                }
                Fill(card, uuid, text);
            }
            person = PersonPicker(rows, UserUuids, ShowPerson);
            card = Card(rows);
            ShowPerson();
            _refreshes.Add(ShowPerson);

            PanelDropdown group = ListRow(rows, "settings.permissions.targetGroup", "settings.permissions.targetGroup.tooltip", Edit, GroupNames);
            void SetGroup(bool add)
            {
                string uuid = person();
                if (Filled(uuid, group.Value))
                {
                    Change(() => BasisNetworkModeration.SetUserGroup(uuid.Trim(), group.Value, add));
                }
            }
            RectTransform row = ButtonRow(rows, "MemberRow", Edit);
            PlayerModerationTools.RowButton(row, "settings.permissions.addUserToGroup", "settings.permissions.addUserToGroup.tooltip", () => SetGroup(true));
            PlayerModerationTools.RowButton(row, "settings.permissions.removeUserFromGroup", "settings.permissions.removeUserFromGroup.tooltip", () => SetGroup(false));
        }
    }
}
