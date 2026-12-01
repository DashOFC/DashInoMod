using System;
using BepInEx;
using BepInEx.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using TMPro;
using UnityEngine;

namespace DashInoMod;

[BepInPlugin("dash.dashinomod", "DashInoMod", "1.0.0")]
public sealed class Plugin : BasePlugin
{
    public override void Load()
    {
        ClassInjector.RegisterTypeInIl2Cpp<DashInoModOverlay>();
        AddComponent<DashInoModOverlay>();

        Log.LogInfo("DashInoMod: overlay visual carregado.");
    }
}

public sealed class DashInoModOverlay : MonoBehaviour
{
    private static readonly Color VidentePurple = new(0.64f, 0.30f, 0.95f, 1f);

    private GUIStyle? _labelStyle;
    private float _nextScanTime;
    private float _volkmannMessageUntil = -1f;
    private bool _roleScreenWasVisible;

    public DashInoModOverlay(IntPtr ptr) : base(ptr)
    {
    }

    private void Update()
    {
        // Procura periodicamente o texto da tela de revelação da função.
        if (Time.unscaledTime < _nextScanTime)
            return;

        _nextScanTime = Time.unscaledTime + 0.2f;
        bool roleScreenVisible = false;

        foreach (TMP_Text label in Resources.FindObjectsOfTypeAll<TMP_Text>())
        {
            if (label == null || !label.isActiveAndEnabled)
                continue;

            string text = label.text?.Trim() ?? "";

            if (string.Equals(text, "Vidente", StringComparison.OrdinalIgnoreCase))
                label.color = VidentePurple;

            if (IsRoleScreenText(text))
                roleScreenVisible = true;
        }

        // Mostra uma vez quando a tela de função aparece, por 3 segundos.
        if (roleScreenVisible && !_roleScreenWasVisible)
            _volkmannMessageUntil = Time.unscaledTime + 3f;

        _roleScreenWasVisible = roleScreenVisible;
    }

    private static bool IsRoleScreenText(string text)
    {
        return text.Contains("Tripulante", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Crewmate", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Impostor", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Vidente", StringComparison.OrdinalIgnoreCase);
    }

    private void OnGUI()
    {
        _labelStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            richText = true,
            fontSize = 20
        };

        // Fixo durante a partida, na parte inferior central.
        GUI.Label(
            new Rect(0, Screen.height - 44, Screen.width, 36),
            "Mod feito por <color=#00D9FF>Dash</color>",
            _labelStyle
        );

        // Centro da tela durante 3 segundos após detectar a revelação.
        if (Time.unscaledTime < _volkmannMessageUntil)
        {
            GUI.Label(
                new Rect(0, (Screen.height - 40) / 2f, Screen.width, 40),
                "<color=#FF8A00>VolkmannGG</color> teve a ideia da função",
                _labelStyle
            );
        }
    }
}
