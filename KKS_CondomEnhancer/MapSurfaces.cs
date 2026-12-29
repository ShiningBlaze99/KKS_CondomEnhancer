using System;
using UnityEngine;

namespace KKS_CondomEnhancer
{
	/// <summary>
	/// A height map of the visible map surfaces around the H point, so that semen stains land on what it visibly falls on
	/// (bed, sofa, desk, floor): most maps have no colliders on their furniture, and their meshes can't be read, but they can be drawn.
	/// Once per H point, a hidden orthographic camera above the characters looks straight down and draws the map (characters, UI and the
	/// plugin's own objects left out) with Unity's built-in depth-and-normals shader; the picture is read back into heights.
	/// Only surfaces facing up are covered (walls are left to the colliders). The game's fluid itself goes through beds; this only places stains.
	/// </summary>
	internal static class MapSurfaces
	{
		private const int Size = 512;

		private const float HalfWidth = 2.5f;

		private static float[] heights;

		private static Vector3 origin;

		private static float cell;

		private static Vector3 builtAt;

		private static bool hasBuilt;

		private static bool failed;

		/// <summary>
		/// What stains on these surfaces compare as "the same surface" (there is no collider)
		/// </summary>
		internal static readonly object Surface = new object();

		internal static bool Ready
		{
			get
			{
				return heights != null;
			}
		}

		internal static void Ensure()
		{
			if (failed)
			{
				return;
			}
			ChaControl female = FirstFemale();
			if (female == null)
			{
				return;
			}
			Vector3 center = female.transform.position;
			if (hasBuilt && (center - builtAt).sqrMagnitude < 1f)
			{
				return;
			}
			hasBuilt = true;
			builtAt = center;
			try
			{
				Build(center);
			}
			catch (Exception ex)
			{
				heights = null;
				Plugin.Log.LogWarning("Semen Stains: couldn't map the surfaces: " + ex.Message);
			}
		}

		private static ChaControl FirstFemale()
		{
			if (Plugin.lstFemale == null)
			{
				return null;
			}
			foreach (ChaControl item in Plugin.lstFemale)
			{
				if (item != null)
				{
					return item;
				}
			}
			return null;
		}

		private static void Build(Vector3 center)
		{
			heights = null;
			Shader shader = Shader.Find("Hidden/Internal-DepthNormalsTexture");
			if (shader == null)
			{
				failed = true;
				Plugin.Log.LogWarning("Semen Stains: Unity's depth shader isn't in the game, stains stay on the colliders only");
				return;
			}
			System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
			//Above the highest character (not above the ceiling): from there down to 3.5 m below the characters' feet
			float top = center.y + 1.2f;
			float feet = center.y;
			foreach (System.Collections.Generic.List<ChaControl> list in new System.Collections.Generic.List<ChaControl>[2] { Plugin.lstFemale, Plugin.lstMale })
			{
				if (list == null)
				{
					continue;
				}
				foreach (ChaControl chara in list)
				{
					if (chara == null)
					{
						continue;
					}
					feet = Mathf.Min(feet, chara.transform.position.y);
					foreach (Renderer renderer in chara.GetComponentsInChildren<SkinnedMeshRenderer>())
					{
						if (renderer.enabled && renderer.gameObject.activeInHierarchy)
						{
							top = Mathf.Max(top, renderer.bounds.max.y);
						}
					}
				}
			}
			float camY = Mathf.Min(top + 0.3f, feet + 2.3f);
			camY = Mathf.Max(camY, feet + 0.8f);
			float far = camY - (feet - 3.5f);
			GameObject go = new GameObject("CondomEnhancer_SurfaceCamera");
			RenderTexture texture = null;
			Texture2D read = null;
			RenderTexture previous = RenderTexture.active;
			try
			{
				Camera camera = go.AddComponent<Camera>();
				camera.enabled = false;
				camera.orthographic = true;
				camera.orthographicSize = HalfWidth;
				camera.aspect = 1f;
				camera.nearClipPlane = 0.01f;
				camera.farClipPlane = far;
				camera.clearFlags = CameraClearFlags.SolidColor;
				camera.backgroundColor = new Color(0.5f, 0.5f, 1f, 1f);
				camera.allowHDR = false;
				camera.allowMSAA = false;
				camera.useOcclusionCulling = false;
				int mask = ~0;
				foreach (int layer in new int[5] { 5, 10, 25, 2, CondomColor.CharacterLayer() })
				{
					mask &= ~(1 << layer);
				}
				camera.cullingMask = mask;
				go.transform.position = new Vector3(center.x, camY, center.z);
				//Looking down, the picture's up = world +Z, right = world +X
				go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
				texture = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
				camera.targetTexture = texture;
				camera.RenderWithShader(shader, "RenderType");
				RenderTexture.active = texture;
				read = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
				read.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
				Color32[] pixels = read.GetPixels32();
				heights = new float[Size * Size];
				int covered = 0;
				float lowest = float.MaxValue;
				float highest = float.MinValue;
				for (int i = 0; i < pixels.Length; i++)
				{
					//Unity's EncodeFloatRG in b, a: depth from the camera / far
					float depth = pixels[i].b / 255f + pixels[i].a / 255f / 255f;
					if (depth >= 0.999f)
					{
						heights[i] = float.NaN;
						continue;
					}
					float h = camY - depth * far;
					heights[i] = h;
					covered++;
					lowest = Mathf.Min(lowest, h);
					highest = Mathf.Max(highest, h);
				}
				cell = HalfWidth * 2f / Size;
				origin = new Vector3(center.x - HalfWidth, 0f, center.z - HalfWidth);
				watch.Stop();
				Plugin.Log.LogInfo($"Semen Stains: surfaces mapped around {center} from {camY:0.00} m: {covered * 100 / pixels.Length}% covered, heights {(covered > 0 ? lowest.ToString("0.00") + " to " + highest.ToString("0.00") : "-")} m, in {watch.Elapsed.TotalMilliseconds:0.0} ms");
				if (covered == 0)
				{
					heights = null;
				}
				else if (Plugin.VerboseLog != null && Plugin.VerboseLog.Value)
				{
					SavePicture(lowest, highest);
				}
			}
			finally
			{
				RenderTexture.active = previous;
				if (texture != null)
				{
					RenderTexture.ReleaseTemporary(texture);
				}
				if (read != null)
				{
					UnityEngine.Object.Destroy(read);
				}
				UnityEngine.Object.Destroy(go);
			}
		}

		/// <summary>
		/// The height map as a picture (BepInEx\CondomEnhancer_surfaces.png: low dark, high bright, unmapped blue, the female red), to check it
		/// </summary>
		private static void SavePicture(float lowest, float highest)
		{
			try
			{
				Texture2D picture = new Texture2D(Size, Size, TextureFormat.RGB24, false);
				Color32[] pixels = new Color32[Size * Size];
				float range = Mathf.Max(0.01f, highest - lowest);
				for (int i = 0; i < pixels.Length; i++)
				{
					float h = heights[i];
					if (float.IsNaN(h))
					{
						pixels[i] = new Color32(0, 0, 90, 255);
						continue;
					}
					byte g = (byte)(30 + 225 * Mathf.Clamp01((h - lowest) / range));
					pixels[i] = new Color32(g, g, g, 255);
				}
				int c = Size / 2;
				for (int y = c - 3; y <= c + 3; y++)
				{
					for (int x = c - 3; x <= c + 3; x++)
					{
						pixels[y * Size + x] = new Color32(255, 0, 0, 255);
					}
				}
				picture.SetPixels32(pixels);
				picture.Apply(false);
				System.IO.File.WriteAllBytes(System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "CondomEnhancer_surfaces.png"), picture.EncodeToPNG());
				UnityEngine.Object.Destroy(picture);
			}
			catch (Exception ex)
			{
				Plugin.Verbose("Semen Stains: couldn't save the surface picture: " + ex.Message);
			}
		}

		/// <summary>
		/// Height of the top surface at this point, if mapped
		/// </summary>
		internal static bool HeightAt(float x, float z, out float height)
		{
			height = 0f;
			if (heights == null)
			{
				return false;
			}
			int ix = Mathf.FloorToInt((x - origin.x) / cell);
			int iz = Mathf.FloorToInt((z - origin.z) / cell);
			if (ix < 0 || iz < 0 || ix >= Size || iz >= Size)
			{
				return false;
			}
			height = heights[iz * Size + ix];
			return !float.IsNaN(height);
		}

		/// <summary>
		/// Surface normal from the neighbouring heights
		/// </summary>
		internal static Vector3 NormalAt(float x, float z)
		{
			float d = cell * 2f;
			if (HeightAt(x - d, z, out float l) && HeightAt(x + d, z, out float r) && HeightAt(x, z - d, out float b) && HeightAt(x, z + d, out float f)
				&& Mathf.Abs(r - l) < 0.1f && Mathf.Abs(f - b) < 0.1f)
			{
				return new Vector3(l - r, 2f * d, b - f).normalized;
			}
			return Vector3.up;
		}

		/// <summary>
		/// The path from a to b goes down through a mapped surface: where
		/// </summary>
		internal static bool Cross(Vector3 a, Vector3 b, out Vector3 point)
		{
			point = b;
			if (heights == null || b.y >= a.y + 0.02f)
			{
				return false;
			}
			//Checked at a few points along the path (it is short: one frame)
			const int steps = 4;
			Vector3 last = a;
			bool lastAbove = !HeightAt(a.x, a.z, out float h0) || a.y > h0 - 0.02f;
			for (int i = 1; i <= steps; i++)
			{
				Vector3 p = Vector3.Lerp(a, b, (float)i / steps);
				if (HeightAt(p.x, p.z, out float h))
				{
					if (lastAbove && p.y <= h + 0.005f && last.y >= h - 0.03f)
					{
						point = new Vector3(p.x, h, p.z);
						return true;
					}
					lastAbove = p.y > h - 0.02f;
				}
				else
				{
					lastAbove = true;
				}
				last = p;
			}
			return false;
		}

		internal static bool Covers(Vector3 point)
		{
			return HeightAt(point.x, point.z, out float _);
		}

		internal static void Clear()
		{
			heights = null;
			hasBuilt = false;
		}
	}
}
