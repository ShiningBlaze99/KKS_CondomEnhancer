using System;
using System.Collections.Generic;
using UnityEngine;

namespace KKS_CondomEnhancer
{
	/// <summary>
	/// One condom color for the condom worn on the penis (ChaReference S_GOMU) and for the condoms that come off or are shot,
	/// so a condom keeps its color when it drops. With Random Color Each Time, every time a condom is put on
	/// (a male's visibleGomu goes from off to on) a new color is picked. Condoms already lying around keep their own color.
	///
	/// The color tints the materials' own colors (multiplies _Color and _ShadowColor; the alpha multiplies _Color's alpha):
	/// white leaves the game's look. Only material instances are changed; the game's assets are not.
	/// The semen inside the filled model (o_gomu_tobinaka) has its own color and brightness.
	/// </summary>
	internal static class CondomColor
	{
		private struct BaseColors
		{
			public bool hasColor;
			public Color color;
			public bool hasShadow;
			public Color shadow;
		}

		private static readonly string[] Logged = new string[6] { "_Color", "_Color4", "_ShadowColor", "_ShadowColor2", "_SpecularColor", "_LineColor" };

		private static Color randomColor = Color.white;

		private static bool wasWorn;

		//Worn condom renderers: the tinted instance put on each, the game's material it replaced, and what was applied last
		private static readonly Dictionary<Renderer, Material> wornTinted = new Dictionary<Renderer, Material>();

		private static readonly Dictionary<Material, Material> originalOf = new Dictionary<Material, Material>();

		private static readonly Dictionary<Material, BaseColors> baseOf = new Dictionary<Material, BaseColors>();

		private static readonly Dictionary<Renderer, Color> wornApplied = new Dictionary<Renderer, Color>();

		//Condoms that got their color when they came off / were shot (InstanceID): they keep it
		private static readonly HashSet<int> tinted = new HashSet<int>();

		private static readonly HashSet<string> loggedMaterials = new HashSet<string>();


		/// <summary>
		/// The color for condoms now: the random one picked when the condom was put on, or the Condom Color setting
		/// </summary>
		internal static Color Current
		{
			get
			{
				Color setting = (Plugin.CondomColorSetting != null) ? Plugin.CondomColorSetting.Value : Color.white;
				if (Plugin.RandomColor != null && Plugin.RandomColor.Value)
				{
					return new Color(randomColor.r, randomColor.g, randomColor.b, setting.a);
				}
				return setting;
			}
		}

		internal static void Update()
		{
			bool worn = AnyWorn();
			if (worn && !wasWorn)
			{
				PutOn();
			}
			wasWorn = worn;
			if (worn)
			{
				ApplyWorn();
			}
		}

		private static void PutOn()
		{
			if (Plugin.RandomColor == null || !Plugin.RandomColor.Value)
			{
				return;
			}
			float saturation = (Plugin.RandomSaturation != null) ? Plugin.RandomSaturation.Value : 0.6f;
			randomColor = Color.HSVToRGB(UnityEngine.Random.value, saturation, 1f);
			Plugin.Verbose($"Condom Color: a condom was put on, new random color {randomColor}");
		}

		private static bool AnyWorn()
		{
			if (Plugin.lstMale == null)
			{
				return false;
			}
			foreach (ChaControl item in Plugin.lstMale)
			{
				if (item != null && item.chaFile?.status != null && item.chaFile.status.visibleGomu)
				{
					return true;
				}
			}
			return false;
		}

		private static void ApplyWorn()
		{
			Color color = Current;
			foreach (ChaControl item in Plugin.lstMale)
			{
				if (item == null)
				{
					continue;
				}
				GameObject gameObject;
				try
				{
					gameObject = item.GetReferenceInfo(ChaReference.RefObjKey.S_GOMU);
				}
				catch (Exception)
				{
					continue;
				}
				if (gameObject == null)
				{
					continue;
				}
				foreach (Renderer renderer in gameObject.GetComponentsInChildren<Renderer>(true))
				{
					if (renderer == null || renderer.sharedMaterial == null)
					{
						continue;
					}
					//The game (or UncensorSelector, a character reload...) may have put its own material back: tint a new copy of it
					if (!wornTinted.TryGetValue(renderer, out Material material) || material == null || renderer.sharedMaterial != material)
					{
						Material original = renderer.sharedMaterial;
						LogMaterial("worn", original);
						material = new Material(original);
						material.name = original.name + " (condom color)";
						originalOf[material] = original;
						baseOf[material] = Capture(original);
						renderer.sharedMaterial = material;
						wornTinted[renderer] = material;
						wornApplied.Remove(renderer);
					}
					if (!wornApplied.TryGetValue(renderer, out Color applied) || applied != color)
					{
						Tint(material, baseOf[material], color);
						wornApplied[renderer] = color;
					}
				}
			}
		}

		/// <summary>
		/// The game's own material behind a worn condom material this class tinted (for copying the worn look without the tint)
		/// </summary>
		internal static Material Untinted(Material material)
		{
			if (material != null && originalOf.TryGetValue(material, out Material original) && original != null)
			{
				return original;
			}
			return material;
		}

		/// <summary>
		/// Give a condom that came off or was shot the current color, once; it keeps it afterwards
		/// </summary>
		internal static void TintNew(GameObject condom)
		{
			if (condom == null || !tinted.Add(condom.GetInstanceID()))
			{
				return;
			}
			//Lit like the characters: the worn condom is on the character layer, lit by the characters' own light;
			//the condom models are on layer 11 (map), lit by the room's light, which made them look much darker
			int layer = CharacterLayer();
			Color color = Current;
			Color semen = (Plugin.SemenColor != null) ? Plugin.SemenColor.Value : Color.white;
			float brightness = (Plugin.SemenBrightness != null) ? Plugin.SemenBrightness.Value : 1f;
			foreach (Renderer renderer in condom.GetComponentsInChildren<Renderer>(true))
			{
				if (renderer == null || renderer.sharedMaterial == null)
				{
					continue;
				}
				if (renderer.gameObject.layer != layer)
				{
					renderer.gameObject.layer = layer;
				}
				Material material = renderer.material;
				BaseColors colors = Capture(material);
				if (renderer.name == "o_gomu_tobinaka")
				{
					LogMaterial("semen", material);
					Tint(material, colors, new Color(semen.r * brightness, semen.g * brightness, semen.b * brightness, semen.a));
				}
				else
				{
					LogMaterial("dropped", material);
					Tint(material, colors, color);
				}
			}
			Plugin.Verbose($"Condom Color: {condom.name} got the color {color}");
		}

		internal static int CharacterLayer()
		{
			if (Plugin.lstMale != null)
			{
				foreach (ChaControl item in Plugin.lstMale)
				{
					try
					{
						GameObject gameObject = item?.GetReferenceInfo(ChaReference.RefObjKey.S_GOMU);
						if (gameObject != null)
						{
							Renderer renderer = gameObject.GetComponentInChildren<Renderer>(true);
							if (renderer != null)
							{
								return renderer.gameObject.layer;
							}
						}
					}
					catch (Exception)
					{
					}
				}
			}
			return 10;
		}

		private static BaseColors Capture(Material material)
		{
			BaseColors result = default(BaseColors);
			if (material.HasProperty("_Color"))
			{
				result.hasColor = true;
				result.color = material.GetColor("_Color");
			}
			if (material.HasProperty("_ShadowColor"))
			{
				result.hasShadow = true;
				result.shadow = material.GetColor("_ShadowColor");
			}
			return result;
		}

		private static void Tint(Material material, BaseColors colors, Color tint)
		{
			if (colors.hasColor)
			{
				material.SetColor("_Color", new Color(colors.color.r * tint.r, colors.color.g * tint.g, colors.color.b * tint.b, colors.color.a * tint.a));
			}
			if (colors.hasShadow)
			{
				material.SetColor("_ShadowColor", new Color(colors.shadow.r * tint.r, colors.shadow.g * tint.g, colors.shadow.b * tint.b, colors.shadow.a));
			}
		}

		//Once per material: its color settings, to find out which ones make the condom look how
		private static void LogMaterial(string what, Material material)
		{
			if (material == null || !loggedMaterials.Add(what + material.name))
			{
				return;
			}
			List<string> list = new List<string>();
			foreach (string name in Logged)
			{
				if (material.HasProperty(name))
				{
					list.Add(name + " " + material.GetColor(name));
				}
			}
			Plugin.Log.LogInfo($"Condom Color: {what} condom material {material.name} (shader {material.shader?.name}, queue {material.renderQueue}): {string.Join(", ", list.ToArray())}");
		}

		/// <summary>
		/// A setting changed: the worn condom takes it at the next frame
		/// </summary>
		internal static void SettingsChanged()
		{
			wornApplied.Clear();
		}

		internal static void ClearAll()
		{
			//The tinted materials stay on the male (he may be used again); only forget them
			wornTinted.Clear();
			originalOf.Clear();
			baseOf.Clear();
			wornApplied.Clear();
			tinted.Clear();
			wasWorn = false;
		}
	}
}
