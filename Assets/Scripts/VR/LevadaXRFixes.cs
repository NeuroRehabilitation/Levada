using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

/// <summary>
/// Runtime fixes for the XR Origin rig (Assets/Prefabs/XR Origin.prefab) after the move to Unity 6 / XRI 3.
/// Runs by itself every time a scene loads; nothing needs to be added to the scenes.
///
/// 1. Teleport: in XRI 3, TeleportationProvider only moves the rig through a LocomotionMediator +
///    XRBodyTransformer. The prefab was built for XRI 2 (LocomotionSystem only), so the trigger selected the
///    waypoint but the rig never moved. The two components are added and wired to the provider.
/// 2. Double laser: the rig has two right-hand controllers, "Teleport Controller" (curved laser, waypoints)
///    and "UI Controller" (straight laser, menus/questionnaires). ScaleManager used to switch one off, but it
///    is no longer in the scenes, so both were on. Scenes with teleport waypoints keep only the Teleport
///    Controller; scenes without waypoints (menus) keep only the UI Controller.
/// 3. Scale: a non-uniform scale on the XR Origin stretches head and hand movement, so it is reset to 1.
/// </summary>
public static class LevadaXRFixes
{
    public const string TeleportControllerName = "Teleport Controller";
    public const string UIControllerName = "UI Controller";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        FixLoadedRigs(); // the first scene has already loaded by now
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        FixLoadedRigs();
    }

    /// <summary>Applies the fixes to every active XR Origin in the loaded scenes. Safe to call more than once.</summary>
    public static void FixLoadedRigs()
    {
        var sceneHasWaypoints =
            Object.FindAnyObjectByType<BaseTeleportationInteractable>(FindObjectsInactive.Exclude) != null;

        foreach (var origin in Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            FixScale(origin);
            FixTeleport(origin);
            ShowOneController(origin, sceneHasWaypoints);
        }
    }

    /// <summary>Teleport scenes: Teleport Controller on, UI Controller off. Call with false to show the UI laser.</summary>
    public static void ShowOneController(XROrigin origin, bool teleport)
    {
        var teleportController = FindChild(origin.transform, TeleportControllerName);
        var uiController = FindChild(origin.transform, UIControllerName);
        if (teleportController == null || uiController == null)
            return; // not the two-controller rig, leave it alone

        teleportController.gameObject.SetActive(teleport);
        uiController.gameObject.SetActive(!teleport);
    }

    static void FixTeleport(XROrigin origin)
    {
        var providers = origin.GetComponentsInChildren<TeleportationProvider>(true);
        if (providers.Length == 0)
            return;

        var mediator = origin.GetComponentInChildren<LocomotionMediator>(true);
        if (mediator == null)
            mediator = origin.gameObject.AddComponent<LocomotionMediator>(); // also adds XRBodyTransformer

        var bodyTransformer = mediator.GetComponent<XRBodyTransformer>();
        if (bodyTransformer != null && bodyTransformer.xrOrigin != origin)
            bodyTransformer.xrOrigin = origin;

        foreach (var provider in providers)
        {
            if (provider.mediator != mediator)
                provider.mediator = mediator;
        }
    }

    static void FixScale(XROrigin origin)
    {
        var scale = origin.transform.localScale;
        var uniform = Mathf.Approximately(scale.x, scale.y) && Mathf.Approximately(scale.y, scale.z);
        if (uniform)
            return;

        Debug.LogWarning($"[Levada XR] '{origin.name}' has scale {scale}, which stretches head and hand movement. " +
                         "Using (1, 1, 1) for this run; set it to 1, 1, 1 in the scene to make it permanent.", origin);
        origin.transform.localScale = Vector3.one;
    }

    static Transform FindChild(Transform root, string childName)
    {
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == childName)
                return child;
        }
        return null;
    }
}
