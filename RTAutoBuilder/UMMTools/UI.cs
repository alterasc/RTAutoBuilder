using UnityEngine;
using GL = UnityEngine.GUILayout;

// Code taken and modified from:
// Vek17 - TabletopTweaks-Core - License: MIT
// Which itself credits:
// Copyright < 2021 > Narria (github user Cabarius) - License: MIT

namespace RTAutoBuilder.UMMTools;

public class NamedAction
{
    public string Name { get; }
    public Action Action { get; }

    public NamedAction(string name, Action action)
    {
        this.Name = name;
        this.Action = action;
    }
}

public static class UI
{
    // Rich text

    public static string Bold(string s) => $"<b>{s}</b>";
    public static string Color(string s, string color) => $"<color={color}>{s}</color>";
    public static string Grey(string s) => Color(s, "#A0A0A0FF");
    public static string Orange(string s) => Color(s, "orange");

    // Layout options

    public static GUILayoutOption Width(float v) => GL.Width(v);

    // Tabs
    public static void TabBar(ref int selected, params NamedAction[] actions)
    {
        if (selected >= actions.Length)
        {
            selected = 0;
        }
        var sel = selected;
        var titles = actions.Select((a, i) => i == sel ? Bold(Orange(a.Name)) : a.Name).ToArray();
        var buttonWidth = actions.Max(a => GUI.skin.button.CalcSize(new GUIContent(a.Name + "___")).x);
        selected = GL.SelectionGrid(selected, titles, actions.Length, Width(buttonWidth * actions.Length));
        GL.BeginVertical("box");
        actions[selected].Action();
        GL.EndVertical();
    }
}