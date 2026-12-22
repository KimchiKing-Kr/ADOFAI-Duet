using System;
using System.Collections.Generic;
using ADOFAI;
using UnityEngine;

namespace Duet
{
    public sealed partial class Plugin
    {
        private readonly Dictionary<bool, Texture> _planetTextures = new Dictionary<bool, Texture>();
        private readonly Dictionary<bool, Color> _planetTints = new Dictionary<bool, Color>();
        private readonly Dictionary<bool, string> _planetNames = new Dictionary<bool, string>();
        private readonly Dictionary<bool, PlanetColorPreset> _planetPresets = new Dictionary<bool, PlanetColorPreset>();
        private readonly Dictionary<bool, bool> _planetRainbow = new Dictionary<bool, bool>();

        private scrPlanet FindPlanet(bool red)
        {
            var p = ADOBase.controller?.playerOne?.planetarySystem;
            if (p == null) return null;
            var planet = red ? p.planetRed : p.planetBlue;
            return planet != null && planet.planetRenderer != null ? planet : null;
        }

        private int _redFrame = -1, _blueFrame = -1;
        private void CachePlanet(bool red)
        {
            if ((red ? _redFrame : _blueFrame) == Time.frameCount) return;
            if (red) _redFrame = Time.frameCount; else _blueFrame = Time.frameCount;
            var planet = FindPlanet(red);
            var renderer = planet?.planetRenderer;
            if (renderer == null) return;
            Texture texture = renderer.sprite?.sprite;
            if (texture != null) _planetTextures[red] = texture;
            Color color = renderer.planetColor.ToRealColor();
            if (renderer.rainbow)
                color = Color.HSVToRGB(PlanetRenderer.rainbowHue, .78f, 1f);
            _planetTints[red] = color;
            var preset = renderer.planetColor.preset;
            if (!_planetNames.ContainsKey(red) || !_planetPresets.TryGetValue(red, out var oldPreset) || oldPreset != preset ||
                !_planetRainbow.TryGetValue(red, out var oldRainbow) || oldRainbow != renderer.rainbow)
            {
                _planetNames[red] = renderer.rainbow
                    ? T("무지개", "Rainbow", "彩虹")
                    : PlanetPresetName(preset, red);
                _planetPresets[red] = preset;
                _planetRainbow[red] = renderer.rainbow;
            }
        }

        private static string PlanetPresetName(PlanetColorPreset preset, bool red)
        {
            switch (preset)
            {
                case PlanetColorPreset.DefaultRed:
                case PlanetColorPreset.CoopRed: return T("빨강", "Red", "红色");
                case PlanetColorPreset.DefaultBlue:
                case PlanetColorPreset.CoopBlue: return T("파랑", "Blue", "蓝色");
                case PlanetColorPreset.Orange:
                case PlanetColorPreset.CoopOrange: return T("주황", "Orange", "橙色");
                case PlanetColorPreset.LightBlue: return T("하늘색", "Light blue", "浅蓝色");
                case PlanetColorPreset.Green:
                case PlanetColorPreset.Grass:
                case PlanetColorPreset.Jungle:
                case PlanetColorPreset.Vine:
                case PlanetColorPreset.CoopGreen: return T("초록", "Green", "绿色");
                case PlanetColorPreset.Pink:
                case PlanetColorPreset.PastelPink:
                case PlanetColorPreset.TransPink:
                case PlanetColorPreset.CoopPink: return T("분홍", "Pink", "粉色");
                case PlanetColorPreset.Purple:
                case PlanetColorPreset.Violet:
                case PlanetColorPreset.NBPurple:
                case PlanetColorPreset.CoopPurple: return T("보라", "Purple", "紫色");
                case PlanetColorPreset.PastelBlue:
                case PlanetColorPreset.TransBlue:
                case PlanetColorPreset.CoopCyan:
                case PlanetColorPreset.Cyan: return T("청록", "Cyan", "青色");
                case PlanetColorPreset.Aqua:
                case PlanetColorPreset.Teal: return T("아쿠아", "Aqua", "水绿色");
                case PlanetColorPreset.Black: return T("검정", "Black", "黑色");
                case PlanetColorPreset.White: return T("흰색", "White", "白色");
                case PlanetColorPreset.Gold: return T("금색", "Gold", "金色");
                case PlanetColorPreset.Rainbow: return T("무지개", "Rainbow", "彩虹");
                case PlanetColorPreset.Crimson:
                case PlanetColorPreset.Maroon: return T("진한 빨강", "Crimson", "深红色");
                case PlanetColorPreset.CoopYellow:
                case PlanetColorPreset.NBYellow: return T("노랑", "Yellow", "黄色");
                case PlanetColorPreset.Stone: return T("돌", "Stone", "石色");
                case PlanetColorPreset.Rust: return T("녹", "Rust", "锈色");
                case PlanetColorPreset.Metal: return T("금속", "Metal", "金属色");
                case PlanetColorPreset.Overseer: return T("관리자", "Overseer", "监督者");
                case PlanetColorPreset.Jester: return T("광대", "Jester", "小丑");
                case PlanetColorPreset.Custom: return T("커스텀 색", "Custom color", "自定义颜色");
                default: return T(red ? "빨강" : "파랑", red ? "Red" : "Blue", red ? "红色" : "蓝色");
            }
        }

        private Color PlanetTint(bool red)
        {
            CachePlanet(red);
            return _planetTints.TryGetValue(red, out var color) ? color : (red ? Red : Blue);
        }

        private string PlanetName(bool red)
        {
            CachePlanet(red);
            return _planetNames.TryGetValue(red, out var name)
                ? name
                : T(red ? "빨강" : "파랑", red ? "Red" : "Blue", red ? "红色" : "蓝色");
        }

        private void DrawNativePlanet(Rect bounds, bool red)
        {
            CachePlanet(red);
            if (!_planetTextures.TryGetValue(red, out var texture) || texture == null) return;
            Color old = GUI.color;
            var renderer = FindPlanet(red)?.planetRenderer;
            GUI.color = renderer != null ? renderer.GetPlanetColor() : Color.white;
            // The native animation sheet contains square frames in one horizontal strip.
            float frame = Mathf.Min(1f, texture.height / (float)texture.width);
            GUI.DrawTextureWithTexCoords(bounds, texture, new Rect(0, 0, frame, 1), true);
            GUI.color = old;
        }
    }
}
