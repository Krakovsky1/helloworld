using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Vzhľad podľa návrhu z Figmy – jedno miesto so všetkými hodnotami.
//  - Scéna StarterIsland ho má uložený priamo v sebe (Global Volume (Figma Look), slnko, ambient, kamera),
//    takže netreba nič spúšťať – vidno ho hneď v editore aj v hre.
//  - Poistka: ak by sa nastavenie zo scény stratilo (napr. pri merge scény), pri spustení hry sa vzhľad
//    nastaví automaticky sám (scéna bez globálneho Volume a s hlavnou kamerou).
//  - Ručne sa dá znovu použiť cez Tools > Tropical Resort > Apply Figma Look (FigmaLookSetup).
public static class FigmaLook
{
    public const string ProfileName = "FigmaLookProfile";
    public const string VolumeName = "Global Volume (Figma Look)";

    // slnko
    public static readonly Color SunColor = new Color(1f, 0.93f, 0.8f);
    public const float SunIntensity = 1.25f;
    public const float SunShadowStrength = 0.7f;

    // jemné "trojfarebné" ambientné svetlo (obloha / horizont / zem)
    public static readonly Color AmbientSky = new Color(0.62f, 0.76f, 0.88f);
    public static readonly Color AmbientEquator = new Color(0.62f, 0.66f, 0.6f);
    public static readonly Color AmbientGround = new Color(0.46f, 0.41f, 0.33f);

    static bool sceneHooked;

    // ---------------- hodnoty ----------------

    /// <summary>Nastaví do profilu Neutral tonemapping, jemný bloom, sýtosť, teplotu a vinetáciu.
    /// onAdded sa zavolá pre každý novo pridaný efekt (editor ho tak uloží do assetu).</summary>
    public static void ConfigureProfile(VolumeProfile profile, Action<VolumeComponent> onAdded = null)
    {
        var tonemapping = GetOrAdd<Tonemapping>(profile, onAdded);
        tonemapping.mode.Override(TonemappingMode.Neutral);

        var bloom = GetOrAdd<Bloom>(profile, onAdded);
        bloom.threshold.Override(1.0f);
        bloom.intensity.Override(0.35f);
        bloom.scatter.Override(0.65f);
        bloom.tint.Override(new Color(1f, 0.93f, 0.8f));

        var color = GetOrAdd<ColorAdjustments>(profile, onAdded);
        color.postExposure.Override(0.15f);
        color.contrast.Override(8f);
        color.saturation.Override(14f);
        color.colorFilter.Override(new Color(1f, 0.985f, 0.95f));

        var wb = GetOrAdd<WhiteBalance>(profile, onAdded);
        wb.temperature.Override(7f);
        wb.tint.Override(2f);

        var vignette = GetOrAdd<Vignette>(profile, onAdded);
        vignette.intensity.Override(0.18f);
        vignette.smoothness.Override(0.45f);
    }

    public static void ApplyCamera(Camera cam)
    {
        if (cam == null) return;
        var data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
    }

    public static void ApplySun(Light light)
    {
        if (light == null || light.type != LightType.Directional) return;
        light.color = SunColor;
        light.intensity = SunIntensity;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = SunShadowStrength;
    }

    public static void ApplyAmbient()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = AmbientSky;
        RenderSettings.ambientEquatorColor = AmbientEquator;
        RenderSettings.ambientGroundColor = AmbientGround;
        RenderSettings.ambientIntensity = 1f;
    }

    public static bool IsFigmaProfile(VolumeProfile profile) =>
        profile != null && profile.name.StartsWith(ProfileName, StringComparison.Ordinal);

    static T GetOrAdd<T>(VolumeProfile profile, Action<VolumeComponent> onAdded) where T : VolumeComponent
    {
        if (!profile.TryGet(out T component))
        {
            component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            onAdded?.Invoke(component);
        }
        component.active = true;
        return component;
    }

    // ---------------- automatické nastavenie pri spustení hry ----------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!sceneHooked)
        {
            SceneManager.sceneLoaded += (scene, _) => EnsureIn(scene);
            sceneHooked = true;
        }
        EnsureIn(SceneManager.GetActiveScene());
    }

    static void EnsureIn(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;

        var cam = Camera.main;
        if (cam == null || cam.gameObject.scene != scene) return;

        foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            if (!v.isGlobal || v.gameObject.scene != scene) continue;
            // Figma look je uložený v scéne -> stačí, aby mala kamera zapnutý post-processing
            if (IsFigmaProfile(v.sharedProfile)) ApplyCamera(cam);
            // iný globálny Volume = scéna má vlastný vzhľad (napr. testovacie scény), nechám ju tak
            return;
        }

        // scéna nemá žiadny globálny Volume -> nastav celý vzhľad
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = ProfileName + " (runtime)";
        ConfigureProfile(profile);

        var go = new GameObject(VolumeName);
        SceneManager.MoveGameObjectToScene(go, scene);
        var volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 1f;
        volume.sharedProfile = profile;

        ApplyCamera(cam);
        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (light.gameObject.scene == scene) ApplySun(light);
        if (SceneManager.GetActiveScene() == scene)
        {
            ApplyAmbient();
            DynamicGI.UpdateEnvironment();
        }

        Debug.Log("Figma Look: scéna '" + scene.name + "' nemala nastavený vzhľad, nastavil som ho automaticky. " +
                  "Natrvalo ho do scény uložíš cez Tools > Tropical Resort > Apply Figma Look.");
    }
}
