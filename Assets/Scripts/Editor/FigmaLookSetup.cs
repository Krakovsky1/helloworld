// Unity: Tools > Tropical Resort > Apply Figma Look
// Natrvalo nastaví vzhľad podľa návrhu z Figmy v aktuálnej scéne a v nastaveniach projektu (hodnoty sú v FigmaLook.cs):
//  - teplé slnko s mäkkými tieňmi (a dosah tieňov pre ortografickú kameru vo vzdialenosti ~70 m),
//  - jemné "trojfarebné" ambientné svetlo (obloha / horizont / zem),
//  - Global Volume s profilom FigmaLookProfile (Neutral tonemapping, jemný bloom, sýtosť, teplota, vinetácia),
//  - post-processing a SMAA na hlavnej kamere, silnejšie SSAO v PC_Renderer.
// StarterIsland ho už má uložený v sebe a v hre sa pri jeho chýbaní nastaví automaticky (FigmaLook.cs),
// takže tento príkaz treba len pre novú scénu alebo keď sa nastavenie v scéne stratí.
// Všetko sa dá vrátiť cez Undo (scéna) alebo ručne v Inspectore.
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class FigmaLookSetup
{
    const string ProfilePath = "Assets/Settings/FigmaLookProfile.asset";
    const string PcRenderer = "Assets/Settings/PC_Renderer.asset";
    const string PcAsset = "Assets/Settings/PC_RPAsset.asset";
    const string MobileAsset = "Assets/Settings/Mobile_RPAsset.asset";

    [MenuItem("Tools/Tropical Resort/Apply Figma Look")]
    public static void Apply()
    {
        var scene = EditorSceneManager.GetActiveScene();

        // ---------- 1) Volume profil ----------
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
        }

        FigmaLook.ConfigureProfile(profile, component => AssetDatabase.AddObjectToAsset(component, profile));
        EditorUtility.SetDirty(profile);

        // ---------- 2) Global Volume v scéne ----------
        Volume volume = null;
        foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            if (v.isGlobal) { volume = v; break; }
        if (volume == null)
        {
            var go = new GameObject(FigmaLook.VolumeName);
            Undo.RegisterCreatedObjectUndo(go, "Apply Figma Look");
            volume = go.AddComponent<Volume>();
        }
        Undo.RecordObject(volume, "Apply Figma Look");
        volume.isGlobal = true;
        volume.priority = 1f;
        volume.sharedProfile = profile;

        // ---------- 3) Kamera ----------
        var cam = Camera.main;
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            Undo.RecordObject(data, "Apply Figma Look");
            FigmaLook.ApplyCamera(cam);
            EditorUtility.SetDirty(data);
        }
        else Debug.LogWarning("Figma Look: v scéne nie je kamera s tagom MainCamera.");

        // ---------- 4) Slnko ----------
        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            Undo.RecordObject(light, "Apply Figma Look");
            FigmaLook.ApplySun(light);
            EditorUtility.SetDirty(light);
        }

        // ---------- 5) Ambientné svetlo ----------
        FigmaLook.ApplyAmbient();

        // ---------- 6) Tiene: dosah pre vzdialenú ortografickú kameru ----------
        foreach (var path in new[] { PcAsset, MobileAsset })
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (asset == null) continue;
            var so = new SerializedObject(asset);
            SetFloat(so, "m_ShadowDistance", 120f);
            SetInt(so, "m_ShadowCascadeCount", 2);
            SetFloat(so, "m_Cascade2Split", 0.6f);
            if (path == PcAsset) SetInt(so, "m_MainLightShadowmapResolution", 4096);
            so.ApplyModifiedProperties();
        }

        // ---------- 7) SSAO (už je v PC_Renderer) - výraznejšie tienenie v kútoch ----------
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(PcRenderer))
        {
            if (obj == null || obj.name != "ScreenSpaceAmbientOcclusion") continue;
            var so = new SerializedObject(obj);
            SetFloat(so, "m_Settings.Intensity", 0.9f);
            SetFloat(so, "m_Settings.Radius", 0.45f);
            SetFloat(so, "m_Settings.DirectLightingStrength", 0.35f);
            so.ApplyModifiedProperties();
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeObject = volume.gameObject;
        Debug.Log("Figma Look: hotovo (Volume profil, kamera, slnko, ambient, tiene, SSAO). Ulož scénu.");
    }

    static void SetFloat(SerializedObject so, string path, float value)
    {
        var p = so.FindProperty(path);
        if (p != null) p.floatValue = value;
        else Debug.LogWarning("Figma Look: nenašiel som nastavenie " + path);
    }

    static void SetInt(SerializedObject so, string path, int value)
    {
        var p = so.FindProperty(path);
        if (p != null) p.intValue = value;
        else Debug.LogWarning("Figma Look: nenašiel som nastavenie " + path);
    }
}
