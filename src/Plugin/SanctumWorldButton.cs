using System;
using UnityEngine;
using UnityEngine.UI;

namespace LoomCoop;

public sealed partial class Bridge
{
    private void RunSanctumButtonRegression()
    {
        var root = new GameObject("LoomCoop_inactive_world_menu_probe"); root.SetActive(false);
        try
        {
            var menu = root.AddComponent(T("SilksongMultiplayer.MultiplayerMenu"));
            var row = new GameObject("world-buttons", typeof(RectTransform)); row.transform.SetParent(root.transform, false);
            GameObject? source = null;
            foreach (string name in new[] { "New", "Import", "Export", "Delete" })
            {
                var original = new GameObject(name, typeof(RectTransform), typeof(Button)); original.transform.SetParent(row.transform, false);
                var label = new GameObject("Label", typeof(RectTransform), typeof(Text)); label.transform.SetParent(original.transform, false);
                source ??= original;
            }
            Set(menu, "worldButtons", row);
            AddSanctumWorldButton(menu); AddSanctumWorldButton(menu);
            var added = row.transform.Find("LoomCoopNewSanctum");
            if (row.transform.childCount != 5 || added == null || added.GetSiblingIndex() != 1
                || added.GetComponentInChildren<Text>(true).text != "新建圣所"
                || ReferenceEquals(added.GetComponent<Button>().onClick, source!.GetComponent<Button>().onClick)
                || ((RectTransform)added).offsetMax.y != 56
                || ((RectTransform)row.transform.Find("Import")).offsetMin.y != 66)
                throw new InvalidOperationException("Native sanctum world button layout/listener regression failed");
            Logger.LogInfo("SANCTUM BUTTON REGRESSION native inactive menu: PASS; upper Import/Export/Delete, lower New/Sanctum; nonoverlapping vertical bands; native label/listener separated; no world created or menu opened");
        }
        finally { UnityEngine.Object.Destroy(root); }
    }
    private static void AddSanctumWorldButton(object __instance)
    {
        if (!Self.runtimeAllowed) return;
        var row = Value(__instance, "worldButtons") as GameObject;
        if (row == null || row.transform.Find("LoomCoopNewSanctum") != null) return;
        var originals = row.GetComponentsInChildren<Button>(true);
        if (originals.Length != 4) throw new InvalidOperationException("Native world action layout changed");
        var template = originals[0];
        var button = UnityEngine.Object.Instantiate(template, row.transform, false);
        button.name = "LoomCoopNewSanctum";
        button.transform.SetSiblingIndex(1);
        button.GetComponentInChildren<Text>(true).text = "新建圣所";
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => AskSanctumWorld(__instance));
        var rect = (RectTransform)row.transform;
        rect.offsetMax = new Vector2(rect.offsetMax.x, 138);
        void Place(Button item, float left, float right, float bottom, float top)
        {
            var r = (RectTransform)item.transform;
            r.anchorMin = new Vector2(left, 0); r.anchorMax = new Vector2(right, 0);
            r.offsetMin = new Vector2(left == 0 ? 0 : 5, bottom);
            r.offsetMax = new Vector2(right == 1 ? 0 : -5, top);
        }
        Place(originals[1], 0, 1f / 3, 66, 122);
        Place(originals[2], 1f / 3, 2f / 3, 66, 122);
        Place(originals[3], 2f / 3, 1, 66, 122);
        Place(originals[0], 0, 0.5f, 0, 56); Place(button, 0.5f, 1, 0, 56);
        var list = Value(__instance, "worldList") as RectTransform;
        if (list != null)
        {
            var scroll = (RectTransform)list.parent.parent;
            scroll.offsetMin = new Vector2(scroll.offsetMin.x, 154);
        }
        Self.Logger.LogInfo("SANCTUM WORLD native world-row button installed; normal New/Import unchanged");
    }
    private static void AskSanctumWorld(object menu)
    {
        Action<string> create = name =>
        {
            // Only this synchronous creation is marked. Cancelling the name
            // dialog cannot leave the next ordinary world in sanctum mode.
            bool previous = Self.newCoop;
            try
            {
                Self.newCoop = true;
                var world = Method(T("SilksongMultiplayer.MpSaveStore"), "CreateWorld")
                    .Invoke(null, new object?[] { name, null, null, "" });
                Set(menu, "world", world);
                Method(menu.GetType(), "RefreshLists").Invoke(menu, null);
                Self.status = "已创建并选中联机圣所世界，选择角色后开始游戏";
            }
            catch (Exception error) { Self.Logger.LogError(error); Self.status = "圣所世界创建失败，请保留日志"; }
            finally { Self.newCoop = previous; }
        };
        Method(menu.GetType(), "AskName").Invoke(menu, new object?[] { "新建联机圣所世界", "圣所世界", create, 20, null });
    }
}
