using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace FastLoading;

[BepInPlugin("Nisile.FastLoading", "FastLoading", "1.0.0")]
public class FastLoadingPlugin : BaseUnityPlugin
{
    internal static FastLoadingPlugin Instance { get; private set; } = null!;
    internal new static ManualLogSource Logger => Instance._logger;
    private ManualLogSource _logger => base.Logger;

    internal static ConfigEntry<bool> SkipSplashScreen = null!;
    internal static ConfigEntry<bool> SkipLevelIntro = null!;
    internal static ConfigEntry<bool> SkipMainMenuCamera = null!;

    private void Awake()
    {
        Instance = this;
        this.gameObject.transform.parent = null;
        this.gameObject.hideFlags = HideFlags.HideAndDontSave;

        SkipSplashScreen = Config.Bind("General", "SkipSplashScreen", true,
            "Skip the Semiwork logo and photosensitivity warning.");
        SkipLevelIntro = Config.Bind("General", "SkipLevelIntro", true,
            "Skip the level loading intro animation.");
        SkipMainMenuCamera = Config.Bind("General", "SkipMainMenuCamera", true,
            "Skip the main menu camera pan and menu appearance animation.");

        var harmony = new Harmony(Info.Metadata.GUID);

        try
        {
            harmony.PatchAll(Assembly.GetExecutingAssembly());
        }
        catch (Exception ex)
        {
            Logger.LogError($"[FastLoading] PatchAll failed: {ex.Message}");
        }

        Logger.LogInfo($"{Info.Metadata.GUID} v{Info.Metadata.Version} loaded. " +
            $"Splash={SkipSplashScreen.Value}, LevelIntro={SkipLevelIntro.Value}, Menu={SkipMainMenuCamera.Value}");
    }
}

internal static class MainMenuReflection
{
    internal static readonly FieldInfo? FirstOpenField =
        AccessTools.Field(typeof(MainMenuOpen), "firstOpen");

    internal static readonly FieldInfo? DoIntroAnimationField =
        AccessTools.Field(typeof(MenuPageMain), "doIntroAnimation");
    internal static readonly FieldInfo? WaitTimerField =
        AccessTools.Field(typeof(MenuPageMain), "waitTimer");
    internal static readonly FieldInfo? AnimateInField =
        AccessTools.Field(typeof(MenuPageMain), "animateIn");
    internal static readonly FieldInfo? MenuPageField =
        AccessTools.Field(typeof(MenuPageMain), "menuPage");
    internal static readonly FieldInfo? PanelLeftField =
        AccessTools.Field(typeof(MenuPageMain), "rectTransformLeft");
    internal static readonly FieldInfo? PanelRightField =
        AccessTools.Field(typeof(MenuPageMain), "rectTransformRight");
    internal static readonly FieldInfo? IntroGroupLeftField =
        AccessTools.Field(typeof(MenuPageMain), "introGroupLeft");
    internal static readonly FieldInfo? IntroGroupRightField =
        AccessTools.Field(typeof(MenuPageMain), "introGroupRight");

    internal static readonly FieldInfo? RectTransformField =
        AccessTools.Field(typeof(MenuPage), "rectTransform");
    internal static readonly FieldInfo? OriginalPositionField =
        AccessTools.Field(typeof(MenuPage), "originalPosition");
    internal static readonly FieldInfo? InteractionBlockedField =
        AccessTools.Field(typeof(MenuPage), "interactionBlocked");
}

[HarmonyPatch(typeof(MenuPageMain), "Start")]
internal static class MainMenuIntroSkipPatch
{
    private static bool _logged;

    private static void Prefix()
    {
        if (!FastLoadingPlugin.SkipMainMenuCamera.Value) return;

        try
        {
            MainMenuOpen? mainMenuOpen = MainMenuOpen.instance;
            if (mainMenuOpen == null) return;

            if (MainMenuReflection.FirstOpenField != null)
                MainMenuReflection.FirstOpenField.SetValue(mainMenuOpen, false);
            else
                mainMenuOpen.firstOpen = false;
        }
        catch (Exception ex)
        {
            FastLoadingPlugin.Logger.LogWarning(
                $"[FastLoading] MainMenuOpen skip failed: {ex.Message}");
        }
    }

    private static void Postfix(MenuPageMain __instance)
    {
        if (!FastLoadingPlugin.SkipMainMenuCamera.Value || __instance == null) return;

        try
        {
            if (MainMenuReflection.DoIntroAnimationField != null)
                MainMenuReflection.DoIntroAnimationField.SetValue(__instance, false);
            else
                __instance.doIntroAnimation = false;

            if (MainMenuReflection.WaitTimerField != null)
                MainMenuReflection.WaitTimerField.SetValue(__instance, 0f);
            else
                __instance.waitTimer = 0f;

            if (MainMenuReflection.AnimateInField != null)
                MainMenuReflection.AnimateInField.SetValue(__instance, false);
            else
                __instance.animateIn = false;

            ResetPanel(__instance, MainMenuReflection.PanelLeftField);
            ResetPanel(__instance, MainMenuReflection.PanelRightField);
            RemoveIntroGroup(__instance, MainMenuReflection.IntroGroupLeftField);
            RemoveIntroGroup(__instance, MainMenuReflection.IntroGroupRightField);

            MenuPage? page = MainMenuReflection.MenuPageField?.GetValue(__instance) as MenuPage;
            if (page == null) page = __instance.GetComponent<MenuPage>();

            if (page != null)
            {
                page.disableIntroAnimation = true;
                page.disableIntroEffect = true;
                if (MainMenuReflection.InteractionBlockedField != null)
                    MainMenuReflection.InteractionBlockedField.SetValue(page, false);
            }

            if (!_logged)
            {
                _logged = true;
                FastLoadingPlugin.Logger.LogInfo("[FastLoading] Main menu intro skipped.");
            }
        }
        catch (Exception ex)
        {
            FastLoadingPlugin.Logger.LogWarning(
                $"[FastLoading] Main menu intro skip failed: {ex.Message}");
        }
    }

    private static void ResetPanel(MenuPageMain instance, FieldInfo? field)
    {
        if (field == null) return;
        if (field.GetValue(instance) is RectTransform panel && panel != null)
            panel.localPosition = Vector3.zero;
    }

    private static void RemoveIntroGroup(MenuPageMain instance, FieldInfo? field)
    {
        if (field == null) return;

        if (field.GetValue(instance) is CanvasGroup group && group != null)
        {
            group.interactable = true;
            group.blocksRaycasts = true;
            UnityEngine.Object.Destroy(group);
        }
        field.SetValue(instance, null);
    }
}

[HarmonyPatch(typeof(MenuPage), "Start")]
internal static class MainMenuPageSnapPatch
{
    private static bool _logged;

    private static void Postfix(MenuPage __instance)
    {
        if (!FastLoadingPlugin.SkipMainMenuCamera.Value || __instance == null) return;
        if (__instance.GetComponent<MenuPageMain>() == null) return;

        try
        {
            RectTransform? rectTransform =
                MainMenuReflection.RectTransformField?.GetValue(__instance) as RectTransform;
            if (rectTransform == null)
                rectTransform = __instance.GetComponent<RectTransform>();
            if (rectTransform == null) return;

            if (MainMenuReflection.OriginalPositionField != null &&
                MainMenuReflection.OriginalPositionField.GetValue(__instance) is Vector2 original)
            {
                rectTransform.localPosition =
                    new Vector3(original.x, original.y, rectTransform.localPosition.z);
            }
            else
            {
                rectTransform.localPosition =
                    new Vector3(0f, 0f, rectTransform.localPosition.z);
            }

            __instance.disableIntroAnimation = true;
            __instance.disableIntroEffect = true;

            if (MainMenuReflection.InteractionBlockedField != null)
                MainMenuReflection.InteractionBlockedField.SetValue(__instance, false);

            __instance.PageStateSet(MenuPage.PageState.Active);

            if (!_logged)
            {
                _logged = true;
                FastLoadingPlugin.Logger.LogInfo(
                    "[FastLoading] Main menu page snapped to final position.");
            }
        }
        catch (Exception ex)
        {
            FastLoadingPlugin.Logger.LogWarning(
                $"[FastLoading] Main menu page snap failed: {ex.Message}");
        }
    }
}

[HarmonyPatch(typeof(CameraMainMenu), "Update")]
internal static class MainMenuCameraSkipPatch
{
    private static bool _resolved;
    private static bool _failed;
    private static bool _logged;
    private static FieldInfo? _introLerp;

    private static void Prefix(CameraMainMenu __instance)
    {
        if (!FastLoadingPlugin.SkipMainMenuCamera.Value || _failed || __instance == null)
            return;

        try
        {
            if (GameDirector.instance == null || GameDirector.instance.currentState != GameDirector.gameState.Main)
                return;

            if (!_resolved)
            {
                _resolved = true;
                _introLerp = AccessTools.Field(typeof(CameraMainMenu), "introLerp");
                if (_introLerp == null)
                {
                    _failed = true;
                    FastLoadingPlugin.Logger.LogWarning(
                        "[FastLoading] CameraMainMenu.introLerp not found; camera pan plays normally.");
                    return;
                }
            }

            if (_introLerp == null) return;
            if ((float)_introLerp.GetValue(__instance) >= 1f) return;

            _introLerp.SetValue(__instance, 1f);

            AnimationCurve curve = __instance.introCurve;
            float value = curve != null ? curve.Evaluate(1f) : 1f;
            __instance.transform.localEulerAngles =
                new Vector3(Mathf.LerpUnclamped(0f, -45f, value), 0f, 0f);

            if (!_logged)
            {
                _logged = true;
                FastLoadingPlugin.Logger.LogInfo("[FastLoading] Main menu camera pan skipped.");
            }
        }
        catch (Exception ex)
        {
            _failed = true;
            FastLoadingPlugin.Logger.LogWarning(
                $"[FastLoading] Camera pan skip failed, playing normally: {ex.Message}");
        }
    }
}

internal static class SplashScreenReflection
{
    private static bool _resolved;
    private static Type? _stateType;
    private static MethodInfo? _stateSet;

    internal static bool SetState(SplashScreen instance, string stateName)
    {
        if (!Resolve()) return false;
        try
        {
            var value = Enum.Parse(_stateType!, stateName);
            _stateSet!.Invoke(instance, new[] { value });
            return true;
        }
        catch (Exception ex)
        {
            FastLoadingPlugin.Logger.LogWarning(
                $"[FastLoading] SetState({stateName}) failed: {ex.Message}");
            return false;
        }
    }

    private static bool Resolve()
    {
        if (_resolved) return _stateSet != null;
        _resolved = true;

        try
        {
            _stateType = typeof(SplashScreen).GetNestedType("State", BindingFlags.Public | BindingFlags.NonPublic);
            if (_stateType == null)
            {
                FastLoadingPlugin.Logger.LogWarning("[FastLoading] SplashScreen.State enum not found.");
                return false;
            }
            _stateSet = AccessTools.Method(typeof(SplashScreen), "StateSet", new[] { _stateType });
            if (_stateSet == null)
            {
                FastLoadingPlugin.Logger.LogWarning("[FastLoading] SplashScreen.StateSet not found.");
                return false;
            }
        }
        catch (Exception ex)
        {
            FastLoadingPlugin.Logger.LogWarning($"[FastLoading] Splash reflection failed: {ex.Message}");
        }
        return _stateSet != null;
    }
}

[HarmonyPatch(typeof(SplashScreen), "StateSemiwork")]
internal static class SplashScreenSemiworkSkipPatch
{
    private static bool Prefix(SplashScreen __instance)
    {
        if (!FastLoadingPlugin.SkipSplashScreen.Value) return true;
        if (!SplashScreenReflection.SetState(__instance, "Done")) return true;

        SplashScreenOverlay.Suppress();
        return false;
    }
}

internal static class SplashScreenOverlay
{
    internal static void Suppress()
    {
        try
        {
            if (VideoOverlay.Instance != null)
                VideoOverlay.Instance.Override(0.01f, 0f, 0.01f);
        }
        catch { }
    }

    internal static void ClearLoadingFade()
    {
        try
        {
            if (LoadingUI.instance != null && LoadingUI.instance.fadeImage != null &&
                LoadingUI.instance.fadeImage.color != Color.clear)
            {
                LoadingUI.instance.fadeImage.color = Color.clear;
            }
        }
        catch { }
    }
}

[HarmonyPatch(typeof(SplashScreen), "StateDone")]
internal static class SplashScreenDonePatch
{
    private static bool _applied;

    [HarmonyPrefix]
    private static void Prefix()
    {
        if (!FastLoadingPlugin.SkipSplashScreen.Value || _applied) return;
        _applied = true;

        FastLoadingPlugin.Logger.LogInfo("[FastLoading] Splash entering Done state.");

        SplashScreenOverlay.Suppress();
        SplashScreenOverlay.ClearLoadingFade();
    }
}

[HarmonyPatch(typeof(SplashScreen), "StateWarning")]
internal static class SplashScreenWarningSkipPatch
{
    private static bool Prefix(SplashScreen __instance)
    {
        if (!FastLoadingPlugin.SkipSplashScreen.Value) return true;
        return !SplashScreenReflection.SetState(__instance, "Done");
    }
}

[HarmonyPatch(typeof(LoadingUI), "LevelAnimationStart")]
internal static class LoadingUISkipLevelIntroPatch
{
    private static bool Prefix(LoadingUI __instance)
    {
        if (!FastLoadingPlugin.SkipLevelIntro.Value)
            return true;

        if (RunManager.instance != null && !RunManager.instance.skipLoadingUI)
        {
            Level? level = LevelGenerator.Instance != null
                ? LevelGenerator.Instance.Level
                : null;

            if (level != null &&
                (SemiFunc.RunIsLevel() ||
                 SemiFunc.IsLevelShop(level) ||
                 SemiFunc.IsLevelArena(level)))
            {
                PlayerAvatar? avatar = PlayerController.instance != null
                    ? PlayerController.instance.playerAvatarScript
                    : null;

                if (avatar == null)
                {
                    FastLoadingPlugin.Logger.LogWarning(
                        "[FastLoading] Player avatar is not ready; playing level animation.");
                    return true;
                }

                __instance.levelAnimationStarted = true;
                __instance.levelAnimationCompleted = true;
                avatar.LoadingLevelAnimationCompleted();

                if (GameDirector.instance != null &&
                    GameDirector.instance.currentState == GameDirector.gameState.Start)
                {
                    GameDirector.instance.gameStateTimer = 0f;
                }

                return false;
            }
        }

        __instance.levelAnimationStarted = true;
        __instance.levelAnimationCompleted = true;
        return false;
    }
}