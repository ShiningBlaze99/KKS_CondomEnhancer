using System;
using System.Collections.Generic;
using UnityEngine;

namespace KKS_CondomEnhancer
{
	public enum FilledCondomRemoval
	{
		WhenCondomTurnedOff,
		WhenPullingOut,
		Never
	}

	/// <summary>
	/// The worn condom after cumming inside:
	/// - each time the male cums inside with a condom on (an *IN_Start animation), the worn condom counts one more fill;
	/// - Semen in Worn Condom: a semen bulb (the filled condom's semen material) in a bulge of the worn condom's material
	///   sits on the penis tip, bigger with each fill;
	/// - Filled Condom Comes Off = When Condom Turned Off: pulling out no longer takes the condom off; once the condom is turned off
	///   (the game's condom / raw insert button), the filled condom drops from the tip.
	/// A new condom put on starts empty.
	/// </summary>
	internal static class WornFill
	{
		internal static int Fills;

		private static bool wasWorn;

		private static string lastAnim = "";

		//Set while the plugin itself takes the condom off, so that turning it off doesn't drop a second one
		internal static bool TakingOff;

		//The game is shooting this condom (cumming outside): it turns the condom off right away, but its own shot (swapped for the
		//filled model in CondomKeeper.SetRigidForcePost) is the one that comes off
		internal static float GameShootUntil;

		private static readonly List<FillBulb> bulbs = new List<FillBulb>();

		internal static FilledCondomRemoval Removal
		{
			get
			{
				return (Plugin.FilledCondomRemovalSetting != null) ? Plugin.FilledCondomRemovalSetting.Value : FilledCondomRemoval.WhenCondomTurnedOff;
			}
		}

		internal static void Update()
		{
			if (Plugin.flags == null)
			{
				return;
			}
			bool worn = Plugin.flags.isCondom && AnyWorn();
			string anim = Plugin.flags.nowAnimStateName ?? "";
			if (anim != lastAnim)
			{
				lastAnim = anim;
				if (worn && IsInsertMode() && anim.EndsWith("IN_Start") && anim.Contains("_IN_"))
				{
					Fills++;
					Plugin.Log.LogInfo($"Worn Condom: came inside with a condom on ({anim}), {Fills} time(s) in this condom");
				}
			}
			if (wasWorn && !worn)
			{
				if (Fills > 0 && Time.time < GameShootUntil)
				{
					Plugin.Log.LogInfo($"Worn Condom: the game is shooting the condom ({Fills} fill(s) in it), it shoots the filled one");
					wasWorn = worn;
					UpdateBulbs(worn);
					return;
				}
				if (Fills > 0 && !TakingOff && Removal == FilledCondomRemoval.WhenCondomTurnedOff)
				{
					Plugin.Log.LogInfo($"Worn Condom: the condom was turned off with {Fills} fill(s) in it, it comes off");
					CondomKeeper.DropFilledCondom();
				}
				Fills = 0;
			}
			else if (!wasWorn && worn)
			{
				Fills = 0;
			}
			else if (!worn && Fills > 0 && Time.time >= GameShootUntil)
			{
				//The game's shot never came: nothing left in a condom that isn't worn
				Fills = 0;
			}
			wasWorn = worn;
			UpdateBulbs(worn);
		}

		private static bool IsInsertMode()
		{
			HFlag.EMode mode = Plugin.flags.mode;
			return mode == HFlag.EMode.sonyu || mode == HFlag.EMode.sonyu3P || mode == HFlag.EMode.sonyu3PMMF;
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

		private static void UpdateBulbs(bool worn)
		{
			bool show = worn && Fills > 0 && Plugin.SemenInWornCondom != null && Plugin.SemenInWornCondom.Value;
			bulbs.RemoveAll((FillBulb x) => x == null);
			if (!show)
			{
				if (bulbs.Count > 0)
				{
					foreach (FillBulb bulb in bulbs)
					{
						UnityEngine.Object.Destroy(bulb.gameObject);
					}
					bulbs.Clear();
				}
				return;
			}
			foreach (ChaControl male in Plugin.lstMale)
			{
				if (male == null || male.chaFile?.status == null || !male.chaFile.status.visibleGomu)
				{
					continue;
				}
				if (bulbs.Exists((FillBulb x) => x.Male == male))
				{
					continue;
				}
				FillBulb created = FillBulb.Create(male);
				if (created != null)
				{
					bulbs.Add(created);
				}
			}
			//Hidden while inserted (it would show at the entrance); back once pulled out
			bool outside = !Inserted();
			foreach (FillBulb bulb in bulbs)
			{
				if (bulb.gameObject.activeSelf != outside)
				{
					bulb.gameObject.SetActive(outside);
				}
			}
		}

		/// <summary>
		/// The penis is in: in an insert mode, any animation but the ones before inserting / after pulling out (Idle, Drop)
		/// </summary>
		private static bool Inserted()
		{
			if (!IsInsertMode())
			{
				return false;
			}
			string anim = Plugin.flags.nowAnimStateName ?? "";
			if (anim.StartsWith("A_", StringComparison.Ordinal))
			{
				anim = anim.Substring(2);
			}
			return !(anim.Length == 0 || anim == "Idle" || anim == "Drop");
		}

		internal static void ClearAll()
		{
			foreach (FillBulb bulb in bulbs)
			{
				if (bulb != null)
				{
					UnityEngine.Object.Destroy(bulb.gameObject);
				}
			}
			bulbs.Clear();
			Fills = 0;
			wasWorn = false;
			lastAnim = "";
			TakingOff = false;
			GameShootUntil = 0f;
		}
	}

	/// <summary>
	/// The semen bulb on one male's penis tip: placed every LateUpdate (after the animation) from the penis bones
	/// </summary>
	internal class FillBulb : MonoBehaviour
	{
		internal ChaControl Male;

		private Transform root;

		private Transform tip;

		private GameObject outer;

		private Renderer outerRenderer;

		private static Mesh sphere;

		private static Material semenMaterial;

		private static bool materialFailed;

		private static readonly string[] TipNames = new string[3] { "cm_J_dan109_00", "cm_J_dan_f_top", "cm_J_dan101_00" };

		internal static FillBulb Create(ChaControl male)
		{
			Transform tip = null;
			foreach (string name in TipNames)
			{
				tip = Find(male.transform, name);
				if (tip != null)
				{
					break;
				}
			}
			Transform root = Find(male.transform, "cm_J_dan100_00");
			if (tip == null || root == null || tip == root)
			{
				Plugin.Log.LogInfo("Worn Condom: the penis bones weren't found, no semen shown in the condom");
				return null;
			}
			Material material = SemenMaterial();
			if (material == null)
			{
				return null;
			}
			GameObject go = new GameObject("CondomEnhancer_SemenInCondom");
			go.layer = CondomColor.CharacterLayer();
			FillBulb bulb = go.AddComponent<FillBulb>();
			bulb.Male = male;
			bulb.root = root;
			bulb.tip = tip;
			go.AddComponent<MeshFilter>().sharedMesh = Sphere();
			MeshRenderer renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = material;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			//The condom's own skin around it, with the worn condom's (tinted) material
			bulb.outer = new GameObject("Skin");
			bulb.outer.layer = go.layer;
			bulb.outer.transform.SetParent(go.transform, false);
			bulb.outer.transform.localScale = Vector3.one * 1.18f;
			bulb.outer.AddComponent<MeshFilter>().sharedMesh = Sphere();
			bulb.outerRenderer = bulb.outer.AddComponent<MeshRenderer>();
			bulb.outerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			bulb.outerRenderer.receiveShadows = false;
			Plugin.Verbose($"Worn Condom: semen shown at {tip.name} of {male.name}");
			bulb.LateUpdate();
			return bulb;
		}

		private static Transform Find(Transform parent, string name)
		{
			if (parent.name == name)
			{
				return parent;
			}
			for (int i = 0; i < parent.childCount; i++)
			{
				Transform found = Find(parent.GetChild(i), name);
				if (found != null)
				{
					return found;
				}
			}
			return null;
		}

		private void LateUpdate()
		{
			if (Male == null || tip == null || root == null)
			{
				Destroy(gameObject);
				return;
			}
			Vector3 axis = tip.position - root.position;
			float length = axis.magnitude;
			if (length < 0.0001f)
			{
				return;
			}
			axis /= length;
			float scale = (Plugin.FillSize != null) ? Plugin.FillSize.Value : 1f;
			float lossy = Mathf.Abs(root.lossyScale.y);
			if (lossy < 0.0001f)
			{
				lossy = 1f;
			}
			//Radius grows with every fill, up to about 3 fills
			float radius = (0.009f + 0.004f * Mathf.Min(WornFill.Fills, 4)) * scale;
			float along = radius * 1.35f;
			//The reservoir sticks out past the tip and sags a little
			Vector3 center = tip.position + axis * (radius * 0.55f) + Vector3.down * (radius * 0.15f);
			transform.SetPositionAndRotation(center, Quaternion.LookRotation(axis, Vector3.ProjectOnPlane(Vector3.up, axis).sqrMagnitude > 0.01f ? Vector3.up : Vector3.forward));
			transform.localScale = new Vector3(radius, radius, along);
			if (outerRenderer != null)
			{
				Material skin = WornMaterial();
				if (skin != null && outerRenderer.sharedMaterial != skin)
				{
					outerRenderer.sharedMaterial = skin;
				}
				outer.SetActive(skin != null);
			}
		}

		private Material WornMaterial()
		{
			try
			{
				GameObject gomu = Male.GetReferenceInfo(ChaReference.RefObjKey.S_GOMU);
				if (gomu == null)
				{
					return null;
				}
				Renderer renderer = gomu.GetComponentInChildren<Renderer>(true);
				return renderer?.sharedMaterial;
			}
			catch (Exception)
			{
				return null;
			}
		}

		private static Material SemenMaterial()
		{
			if (semenMaterial != null)
			{
				return semenMaterial;
			}
			if (materialFailed)
			{
				return null;
			}
			Material liquid = SemenStains.LiquidMaterial();
			if (liquid == null)
			{
				materialFailed = true;
				Plugin.Log.LogWarning("Worn Condom: the game's semen material wasn't found, no semen shown in the condom");
				return null;
			}
			Texture2D white = new Texture2D(4, 4, TextureFormat.RGBA32, false);
			Color32[] pixels = new Color32[16];
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i] = new Color32(250, 250, 246, 235);
			}
			white.SetPixels32(pixels);
			white.Apply(false, true);
			liquid.mainTexture = white;
			liquid.mainTextureScale = Vector2.one;
			liquid.mainTextureOffset = Vector2.zero;
			liquid.name = "CondomEnhancer_SemenInCondom";
			semenMaterial = liquid;
			ApplyColor();
			return semenMaterial;
		}

		private static Color baseColor = Color.white;

		private static Color baseShadow = Color.white;

		private static bool captured;

		internal static void ApplyColor()
		{
			if (semenMaterial == null)
			{
				return;
			}
			if (!captured)
			{
				captured = true;
				if (semenMaterial.HasProperty("_Color"))
				{
					baseColor = semenMaterial.GetColor("_Color");
				}
				if (semenMaterial.HasProperty("_ShadowColor"))
				{
					baseShadow = semenMaterial.GetColor("_ShadowColor");
				}
			}
			Color semen = (Plugin.SemenColor != null) ? Plugin.SemenColor.Value : Color.white;
			float brightness = (Plugin.SemenBrightness != null) ? Plugin.SemenBrightness.Value : 1f;
			if (semenMaterial.HasProperty("_Color"))
			{
				semenMaterial.SetColor("_Color", new Color(baseColor.r * semen.r * brightness, baseColor.g * semen.g * brightness, baseColor.b * semen.b * brightness, baseColor.a * semen.a));
			}
			if (semenMaterial.HasProperty("_ShadowColor"))
			{
				semenMaterial.SetColor("_ShadowColor", new Color(baseShadow.r * semen.r * brightness, baseShadow.g * semen.g * brightness, baseShadow.b * semen.b * brightness, baseShadow.a));
			}
		}

		/// <summary>
		/// A unit sphere (radius 1), scaled into an egg along the penis by the transform
		/// </summary>
		private static Mesh Sphere()
		{
			if (sphere != null)
			{
				return sphere;
			}
			const int rings = 10;
			const int segments = 16;
			List<Vector3> vertices = new List<Vector3>();
			List<Vector3> normals = new List<Vector3>();
			List<Vector2> uvs = new List<Vector2>();
			for (int r = 0; r <= rings; r++)
			{
				float theta = Mathf.PI * r / rings;
				for (int s = 0; s <= segments; s++)
				{
					float phi = Mathf.PI * 2f * s / segments;
					Vector3 n = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Sin(theta) * Mathf.Sin(phi), Mathf.Cos(theta));
					vertices.Add(n);
					normals.Add(n);
					uvs.Add(new Vector2((float)s / segments, (float)r / rings));
				}
			}
			List<int> triangles = new List<int>();
			for (int r = 0; r < rings; r++)
			{
				for (int s = 0; s < segments; s++)
				{
					int a = r * (segments + 1) + s;
					int b = a + segments + 1;
					//Clockwise seen from outside
					triangles.Add(a);
					triangles.Add(b);
					triangles.Add(a + 1);
					triangles.Add(a + 1);
					triangles.Add(b);
					triangles.Add(b + 1);
				}
			}
			sphere = new Mesh();
			sphere.name = "CondomEnhancer_Bulb";
			sphere.SetVertices(vertices);
			sphere.SetNormals(normals);
			sphere.SetUVs(0, uvs);
			sphere.SetTriangles(triangles, 0);
			sphere.RecalculateTangents();
			sphere.RecalculateBounds();
			return sphere;
		}
	}
}
