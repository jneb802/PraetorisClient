using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PraetorisClient.MainMenu
{
    // Daylight for a menu scene, the way EnvMan.SetEnv lights the world in game. EnvMan does not exist at the menu.
    // Values: the game's Deep North "Twilight_Clear" environment (_LocationList_DeepNorth), at day.
    internal sealed class MenuSceneLight
    {
        private const float DayFraction = 0.42f;
        private const float SunAngle = 45f;
        private const float SunIntensity = 0.9f;
        private const float FogDensity = 0.01f;
        private static readonly Color SunColor = new(0.651f, 0.784f, 0.855f);
        private static readonly Color AmbientColor = new(0.361f, 0.381f, 0.5f);
        private static readonly Color FogColor = new(0.435f, 0.569f, 0.698f);
        private static readonly Color SunFogColor = new(0.835f, 0.4f, 0.224f);

        private static readonly int SkyboxSunDir = Shader.PropertyToID("_SkyboxSunDir");
        private static readonly int SunDir = Shader.PropertyToID("_SunDir");
        private static readonly int SunFogColorId = Shader.PropertyToID("_SunFogColor");
        private static readonly int SunColorId = Shader.PropertyToID("_SunColor");
        private static readonly int AmbientColorId = Shader.PropertyToID("_AmbientColor");

        private readonly Camera _camera;
        private readonly Light _sun;
        private readonly List<Light> _hiddenLights = new();
        private readonly Color _fogColor = RenderSettings.fogColor;
        private readonly float _fogDensity = RenderSettings.fogDensity;
        private readonly AmbientMode _ambientMode = RenderSettings.ambientMode;
        private readonly Color _ambientLight = RenderSettings.ambientLight;
        private readonly Vector4 _skyboxSunDir = Shader.GetGlobalVector(SkyboxSunDir);
        private readonly Vector4 _sunDir = Shader.GetGlobalVector(SunDir);
        private readonly Color _sunFogColor = Shader.GetGlobalColor(SunFogColorId);
        private readonly Color _sunColor = Shader.GetGlobalColor(SunColorId);
        private readonly Color _ambientColor = Shader.GetGlobalColor(AmbientColorId);

        private MenuSceneLight(Camera camera, Light sun)
        {
            _camera = camera;
            _sun = sun;
        }

        // The scene's own sun replaces the vanilla menu's directional lights. The sun sits under the menu scene object,
        // so it goes away with the start scene.
        internal static MenuSceneLight Apply(Camera camera, Transform parent)
        {
            Light sun = new GameObject("MenuSceneSun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.SetParent(parent, false);

            MenuSceneLight light = new(camera, sun);
            foreach (Light other in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (other != sun && other.type == LightType.Directional && other.enabled)
                {
                    other.enabled = false;
                    light._hiddenLights.Add(other);
                }
            }

            light.Update();
            return light;
        }

        internal void Update()
        {
            _sun.transform.rotation = Quaternion.Euler(SunAngle - 90f, 0f, 0f) * Quaternion.Euler(0f, -90f, 0f) *
                Quaternion.Euler(360f * DayFraction - 90f, 0f, 0f);
            _sun.intensity = SunIntensity;
            _sun.color = SunColor;
            if (_camera != null)
            {
                _sun.transform.position = _camera.transform.position - _sun.transform.forward * 3000f;
            }

            RenderSettings.fogColor = FogColor;
            RenderSettings.fogDensity = FogDensity;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = AmbientColor;
            Vector3 toSun = -_sun.transform.forward;
            Shader.SetGlobalVector(SkyboxSunDir, toSun);
            Shader.SetGlobalVector(SunDir, toSun);
            Shader.SetGlobalColor(SunFogColorId, SunFogColor);
            Shader.SetGlobalColor(SunColorId, SunColor * SunIntensity);
            Shader.SetGlobalColor(AmbientColorId, AmbientColor);
        }

        internal void Restore()
        {
            foreach (Light other in _hiddenLights)
            {
                if (other != null)
                {
                    other.enabled = true;
                }
            }

            RenderSettings.fogColor = _fogColor;
            RenderSettings.fogDensity = _fogDensity;
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientLight = _ambientLight;
            Shader.SetGlobalVector(SkyboxSunDir, _skyboxSunDir);
            Shader.SetGlobalVector(SunDir, _sunDir);
            Shader.SetGlobalColor(SunFogColorId, _sunFogColor);
            Shader.SetGlobalColor(SunColorId, _sunColor);
            Shader.SetGlobalColor(AmbientColorId, _ambientColor);
        }
    }
}
