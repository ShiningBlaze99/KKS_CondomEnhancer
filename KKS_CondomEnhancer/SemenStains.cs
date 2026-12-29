using System;
using System.Collections.Generic;
using HarmonyLib;
using Obi;
using UnityEngine;

namespace KKS_CondomEnhancer
{
	/// <summary>
	/// Semen Stains: where the game's semen (the Obi fluid particles shot by the male emitters) touches the map
	/// (floor, bed, walls, furniture), a stain stays, until the end of H or the Clear Semen Stains shortcut.
	/// - Every frame each live particle's movement since the last frame is ray cast against the map's colliders;
	///   a particle that slows down right above a surface (it rests on it) lands too.
	/// - A particle that dies in mid-air (lifespan over, or cleared at the next action) while still flying keeps going
	///   on a ballistic path for a moment: where that path meets the map, it lands.
	/// - Particles landing close to an existing stain make it grow instead of making a new one.
	/// - A stain is a small grid mesh laid onto the surface (each vertex ray cast onto it), so it follows bumps, bed sheets
	///   and edges; the parts that hang over an edge are left out.
	/// - Look: a copy of the semen material of the game's filled condom model (c_m_gomunaka, see-through liquid shader)
	///   with a stain texture made in code; Sprites/Default if that model isn't found.
	/// Characters, kept condoms and other moving rigidbodies are never stained.
	/// </summary>
	public enum StainLook
	{
		Matte,
		Glossy
	}

	internal static class SemenStains
	{
		private class Track
		{
			public Vector3 pos;
			public Vector3 vel;
			public bool landed;
			public int seen;
			//Frames it has stayed still without landing (resting on a body, or stuck in the air): checked a few times, then left alone
			public int still;
		}

		private static readonly List<Stain> stains = new List<Stain>();

		//Solver index → its particle's last position: the solver index follows a particle while it lives
		private static readonly Dictionary<long, Track> tracks = new Dictionary<long, Track>();

		private static readonly List<long> gone = new List<long>();

		private static ObiEmitterCtrl[] emitters = new ObiEmitterCtrl[0];

		//The Obi emitters that hold the particles: ObiEmitterCtrl.obiEmitters (a list; obiEmitter alone is empty)
		private static readonly List<ObiEmitter> actors = new List<ObiEmitter>();

		private static float nextEmitterSearch;

		private static int frame;

		private static int mapMask = -1;

		private static float lastTime;

		private const int Variants = 4;

		//Diagnostics for each shot (logged once, a few seconds after it): what the particles did
		private static float statsUntil;
		private static string statsEmitter;
		private static int statsEmitters, statsMaxActive, statsNew, statsLanded, statsRested, statsDied, statsBallistic, statsBallisticHit, statsJumps;
		private static float statsMinY = float.MaxValue, statsMaxSpeed;
		private static Vector3 statsFirstPos;
		private static bool statsHasPos, statsNotLoaded;

		internal static void OnShot(ObiEmitterCtrl ctrl)
		{
			if (statsUntil > 0f)
			{
				return;
			}
			statsUntil = Time.time + 4f;
			statsEmitter = ctrl != null ? ctrl.name : "?";
			statsEmitters = statsMaxActive = statsNew = statsLanded = statsRested = statsDied = statsBallistic = statsBallisticHit = statsJumps = 0;
			statsMinY = float.MaxValue;
			statsMaxSpeed = 0f;
			statsHasPos = false;
			statsNotLoaded = false;
			statsCostTotal = statsCostMax = 0.0;
			statsCostFrames = statsRaycasts = statsBuilds = 0;
			statsBuildMs = 0.0;
			nextEmitterSearch = 0f;
		}

		private static void LogStats()
		{
			statsUntil = 0f;
			float floor = float.MaxValue;
			foreach (List<ChaControl> list in new List<ChaControl>[2] { Plugin.lstFemale, Plugin.lstMale })
			{
				if (list == null)
				{
					continue;
				}
				foreach (ChaControl c in list)
				{
					if (c != null)
					{
						floor = Mathf.Min(floor, c.transform.position.y);
					}
				}
			}
			string below = "";
			if (statsHasPos)
			{
				below = CastMap(statsFirstPos, Vector3.down, 5f, out RaycastHit hit)
					? $", map below the first particle: {hit.collider.name} (layer {hit.collider.gameObject.layer}) {hit.distance:0.00} m down"
					: ", no map collider below the first particle (mask " + Convert.ToString(MapMask, 2) + ")";
			}
			Plugin.Log.LogInfo($"Semen Stains: shot from {statsEmitter}: {emitters.Length} emitters ({actors.Count} Obi emitters) watched (of {foundAll}; urine {foundUrine}, female {foundFemale}){(statsNotLoaded ? " (some not loaded)" : "")}, " +
				$"most particles alive {statsMaxActive}, new {statsNew}, landed {statsLanded} (resting {statsRested}), died {statsDied}, " +
				$"died flying {statsBallistic} (landed {statsBallisticHit}), re-emitted {statsJumps}, fastest {statsMaxSpeed:0.0} m/s, " +
				$"lowest {(statsMinY == float.MaxValue ? "-" : (statsMinY - floor).ToString("0.00"))} m above the characters' feet{below}; {Count} stains; " +
				$"cost {(statsCostFrames > 0 ? statsCostTotal / statsCostFrames : 0.0):0.000} ms/frame average, {statsCostMax:0.000} ms max, {statsRaycasts} ray casts in {statsCostFrames} frames; stain meshes built {statsBuilds} times, {statsBuildMs:0.00} ms in all");
		}

		private static Texture2D[] textures;

		private static Material[] materials;

		private static bool liquidLook;

		private static bool materialFailed;

		private static readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

		private static double statsCostTotal, statsCostMax;

		private static int statsCostFrames, statsRaycasts, statsBuilds;

		internal static double statsBuildMs;

		internal static void CountBuild(double ms)
		{
			if (statsUntil > 0f)
			{
				statsBuilds++;
				statsBuildMs += ms;
			}
		}

		internal static void Update()
		{
			watch.Reset();
			watch.Start();
			try
			{
				Step();
			}
			finally
			{
				watch.Stop();
				if (statsUntil > 0f)
				{
					double ms = watch.Elapsed.TotalMilliseconds;
					statsCostTotal += ms;
					statsCostMax = System.Math.Max(statsCostMax, ms);
					statsCostFrames++;
				}
			}
		}

		private static void Step()
		{
			if (Plugin.SemenStainsEnabled == null || !Plugin.SemenStainsEnabled.Value)
			{
				if (tracks.Count > 0)
				{
					tracks.Clear();
				}
				return;
			}
			if (Plugin.ClearStainsKey != null && Plugin.ClearStainsKey.Value.IsDown())
			{
				Clear();
			}
			float dt = Time.time - lastTime;
			lastTime = Time.time;
			if (dt <= 0f)
			{
				return;
			}
			if (Time.unscaledTime >= nextEmitterSearch)
			{
				nextEmitterSearch = Time.unscaledTime + 1f;
				FindEmitters();
				if (actors.Count > 0)
				{
					//Ready before the first shot (both take a moment): the stain materials, the map's surfaces around here
					EnsureMaterials();
					MapSurfaces.Ensure();
				}
			}
			frame++;
			if (statsUntil > 0f && Time.time >= statsUntil)
			{
				LogStats();
			}
			bool stats = statsUntil > 0f;
			for (int e = 0; e < actors.Count; e++)
			{
				ObiEmitter emitter = actors[e];
				if (emitter == null || !emitter.isLoaded || emitter.solverIndices == null)
				{
					statsNotLoaded = true;
					continue;
				}
				int count = Mathf.Min(emitter.activeParticleCount, emitter.solverIndices.Length);
				if (stats)
				{
					statsMaxActive = Mathf.Max(statsMaxActive, count);
				}
				long key0 = (long)emitter.GetInstanceID() << 32;
				for (int i = 0; i < count; i++)
				{
					int index = emitter.solverIndices[i];
					Vector3 pos = emitter.GetParticlePosition(index);
					long key = key0 | (uint)index;
					if (!tracks.TryGetValue(key, out Track track))
					{
						tracks[key] = new Track { pos = pos, seen = frame };
						if (stats)
						{
							statsNew++;
							if (!statsHasPos)
							{
								statsHasPos = true;
								statsFirstPos = pos;
							}
						}
						continue;
					}
					track.seen = frame;
					Vector3 move = pos - track.pos;
					if (move.sqrMagnitude > 1f)
					{
						//Jumped (re-emitted from the tip): a new particle
						track.pos = pos;
						track.vel = Vector3.zero;
						track.landed = false;
						statsJumps++;
						continue;
					}
					track.vel = move / dt;
					if (stats)
					{
						statsMinY = Mathf.Min(statsMinY, pos.y);
						statsMaxSpeed = Mathf.Max(statsMaxSpeed, track.vel.magnitude);
					}
					if (!track.landed)
					{
						float distance = move.magnitude;
						if (distance > 0.0005f)
						{
							track.still = 0;
							if (MapSurfaces.Cross(track.pos, pos, out Vector3 onTop))
							{
								LandOnMap(onTop, track.vel);
								track.landed = true;
								statsLanded++;
							}
							else if (CastMap(track.pos, move / distance, distance + 0.01f, out RaycastHit hit))
							{
								Land(hit, track.vel);
								track.landed = true;
								statsLanded++;
							}
						}
						else
						{
							//Resting on (or just above) a surface: stopped there by a fluid collider. Checked on the 2nd, 10th and 30th still frame
							//only; a particle still after that (on a body) is left alone, so resting semen costs nothing
							track.still++;
							bool check = track.still == 2 || track.still == 10 || track.still == 30;
							if (check && MapSurfaces.HeightAt(pos.x, pos.z, out float top) && pos.y - top > -0.03f && pos.y - top < 0.15f
								&& !BodyBelow(pos, pos.y - top + 0.01f))
							{
								LandOnMap(new Vector3(pos.x, top, pos.z), Vector3.zero);
								track.landed = true;
								statsLanded++;
								statsRested++;
							}
							else if (check && CastMap(pos + Vector3.up * 0.005f, Vector3.down, 0.15f, out RaycastHit hit2, characterBlocks: true))
							{
								Land(hit2, Vector3.zero);
								track.landed = true;
								statsLanded++;
								statsRested++;
							}
							else if (track.still > 30)
							{
								track.landed = true;
							}
						}
					}
					track.pos = pos;
				}
			}
			//Particles no longer alive: if they died flying, follow them a little further
			gone.Clear();
			foreach (KeyValuePair<long, Track> item in tracks)
			{
				if (item.Value.seen != frame)
				{
					gone.Add(item.Key);
				}
			}
			foreach (long key in gone)
			{
				Track track = tracks[key];
				tracks.Remove(key);
				statsDied++;
				if (!track.landed && track.vel.sqrMagnitude > 0.09f && flying.Count < 400)
				{
					flying.Enqueue(track);
				}
			}
			//At most 25 of them per frame (all the semen can disappear at once when the game clears it)
			for (int i = 0; i < 25 && flying.Count > 0; i++)
			{
				Track track = flying.Dequeue();
				statsBallistic++;
				if (Ballistic(track.pos, track.vel))
				{
					statsBallisticHit++;
				}
			}
		}

		private static readonly Queue<Track> flying = new Queue<Track>();

		private static int foundAll, foundUrine, foundFemale;

		private static void FindEmitters()
		{
			List<ObiEmitterCtrl> list = new List<ObiEmitterCtrl>();
			ObiEmitterCtrl[] all = UnityEngine.Object.FindObjectsOfType<ObiEmitterCtrl>();
			foundAll = all.Length;
			foundUrine = foundFemale = 0;
			foreach (ObiEmitterCtrl ctrl in all)
			{
				if (ctrl == null)
				{
					continue;
				}
				bool urine = false;
				try
				{
					urine = Traverse.Create(ctrl).Field("Urine").GetValue<bool>();
				}
				catch (Exception)
				{
				}
				if (urine)
				{
					foundUrine++;
					continue;
				}
				ChaControl chara = ctrl.GetComponentInParent<ChaControl>();
				if (chara != null && chara.sex != 0 && (Plugin.FemaleFluidStains == null || !Plugin.FemaleFluidStains.Value))
				{
					foundFemale++;
					continue;
				}
				list.Add(ctrl);
			}
			if (list.Count != emitters.Length)
			{
				Plugin.Log.LogInfo($"Semen Stains: {list.Count} fluid emitters: " + string.Join(", ", list.ConvertAll((ObiEmitterCtrl x) => x.name + (x.GetComponentInParent<ChaControl>() is ChaControl c ? " (" + c.name + ")" : "")).ToArray()));
			}
			emitters = list.ToArray();
			actors.Clear();
			foreach (ObiEmitterCtrl ctrl in emitters)
			{
				try
				{
					if (Traverse.Create(ctrl).Field("obiEmitters").GetValue() is System.Collections.IList many)
					{
						foreach (object item in many)
						{
							if (item is ObiEmitter actor && actor != null && !actors.Contains(actor))
							{
								actors.Add(actor);
							}
						}
					}
					ObiEmitter single = Traverse.Create(ctrl).Field("obiEmitter").GetValue<ObiEmitter>();
					if (single != null && !actors.Contains(single))
					{
						actors.Add(single);
					}
				}
				catch (Exception)
				{
				}
			}
		}

		private static bool Ballistic(Vector3 pos, Vector3 vel)
		{
			const float step = 0.035f;
			for (float t = 0f; t < 1.05f; t += step)
			{
				Vector3 next = pos + vel * step;
				vel += Physics.gravity * step;
				Vector3 move = next - pos;
				float distance = move.magnitude;
				if (MapSurfaces.Cross(pos, next, out Vector3 onTop))
				{
					LandOnMap(onTop, vel);
					return true;
				}
				if (distance > 0f && CastMap(pos, move / distance, distance, out RaycastHit hit))
				{
					Land(hit, vel);
					return true;
				}
				pos = next;
			}
			return false;
		}

		/// <summary>
		/// Layers that collide with the game's shot condom (layer 25), which lands on every map: those are the map's;
		/// without the characters' and the condoms' own layers
		/// </summary>
		internal static int MapMask
		{
			get
			{
				if (mapMask == -1)
				{
					//Every layer but Ignore Raycast, UI and the characters': maps put their colliders on various layers, and in H
					//the floor under the characters is often only the game's own plane (atari_yuka, layer 25, under the female)
					int mask = ~0;
					mask &= ~(1 << 2);
					mask &= ~(1 << 10);
					mask &= ~(1 << CondomColor.CharacterLayer());
					mask &= ~(1 << 5);
					mapMask = mask;
					Plugin.Log.LogInfo($"Semen Stains: map layer mask {Convert.ToString(mask, 2)}");
				}
				return mapMask;
			}
		}

		private static readonly RaycastHit[] hits = new RaycastHit[16];

		/// <summary>
		/// Nearest map surface along the ray. characterBlocks: a character's collider closer than it means the semen is on the body, not the map
		/// </summary>
		internal static bool CastMap(Vector3 origin, Vector3 direction, float distance, out RaycastHit result, bool characterBlocks = false)
		{
			result = default(RaycastHit);
			statsRaycasts++;
			int n = Physics.RaycastNonAlloc(origin, direction, hits, distance, ~0, QueryTriggerInteraction.Ignore);
			float best = float.MaxValue;
			float character = float.MaxValue;
			bool found = false;
			int mask = MapMask;
			//Inside the height map, what faces up is taken from the map (the visible bed, desk, floor), not from colliders:
			//the game's invisible floor plane and ksPlug's ground lie under beds and go on in the air past their edges
			bool mapped = MapSurfaces.Ready;
			for (int i = 0; i < n; i++)
			{
				Collider collider = hits[i].collider;
				if (collider == null)
				{
					continue;
				}
				int kind = Kind(collider, mask);
				if (kind == 1)
				{
					if (mapped && hits[i].normal.y > 0.6f && MapSurfaces.Covers(hits[i].point))
					{
						continue;
					}
					if (hits[i].distance < best)
					{
						best = hits[i].distance;
						result = hits[i];
						found = true;
					}
				}
				else if (characterBlocks && kind == 2)
				{
					character = Mathf.Min(character, hits[i].distance);
				}
			}
			return found && !(characterBlocks && character < best);
		}

		//Collider → 1 map, 2 character, 0 other: looked up once per collider (GetComponentInParent on every hit adds up)
		private static readonly Dictionary<int, int> kinds = new Dictionary<int, int>();

		private static int Kind(Collider collider, int mask)
		{
			Rigidbody body = collider.attachedRigidbody;
			if (body != null && !body.isKinematic)
			{
				//Moving things (shot condoms) change; not cached
				return 0;
			}
			int id = collider.GetInstanceID();
			if (kinds.TryGetValue(id, out int kind))
			{
				return kind;
			}
			if (((1 << collider.gameObject.layer) & mask) != 0 && IsMap(collider))
			{
				kind = 1;
			}
			else if (collider.GetComponentInParent<ChaControl>() != null)
			{
				kind = 2;
			}
			else
			{
				kind = 0;
			}
			if (kinds.Count > 5000)
			{
				kinds.Clear();
			}
			kinds[id] = kind;
			return kind;
		}

		private static bool IsMap(Collider collider)
		{
			if (collider == null)
			{
				return false;
			}
			Rigidbody body = collider.attachedRigidbody;
			if (body != null && !body.isKinematic)
			{
				return false;
			}
			if (collider.GetComponentInParent<KeptCondom>() != null)
			{
				return false;
			}
			//The game's floor plane under the female (atari_yuka) counts as the floor; the rest of the characters doesn't
			return collider.GetComponentInParent<ChaControl>() == null || IsFloorPlane(collider.transform);
		}

		private static bool IsFloorPlane(Transform t)
		{
			for (int i = 0; i < 3 && t != null; i++, t = t.parent)
			{
				if (t.name.StartsWith("atari_yuka", StringComparison.Ordinal))
				{
					return true;
				}
			}
			return false;
		}

		private static void Land(RaycastHit hit, Vector3 velocity)
		{
			LandAt(hit.point, hit.normal, hit.collider, velocity, $"{hit.collider.name} (layer {hit.collider.gameObject.layer})");
		}

		private static void LandOnMap(Vector3 point, Vector3 velocity)
		{
			LandAt(point, MapSurfaces.NormalAt(point.x, point.z), MapSurfaces.Surface, velocity, "the mapped surface");
		}

		private static readonly RaycastHit[] bodyHits = new RaycastHit[8];

		//A character's collider right under the point (the semen is on the body)
		private static bool BodyBelow(Vector3 pos, float distance)
		{
			int n = Physics.RaycastNonAlloc(pos + Vector3.up * 0.005f, Vector3.down, bodyHits, Mathf.Max(0.01f, distance), ~0, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < n; i++)
			{
				if (bodyHits[i].collider != null && Kind(bodyHits[i].collider, MapMask) == 2)
				{
					return true;
				}
			}
			return false;
		}

		private static void LandAt(Vector3 point, Vector3 normal, object surface, Vector3 velocity, string what)
		{
			stains.RemoveAll((Stain x) => x == null);
			float size = (Plugin.StainSize != null) ? Plugin.StainSize.Value : 1f;
			foreach (Stain stain in stains)
			{
				if (stain.TryAdd(point, normal, surface, size))
				{
					return;
				}
			}
			if (!EnsureMaterials())
			{
				return;
			}
			int variant = UnityEngine.Random.Range(0, Variants);
			GameObject go = new GameObject("CondomEnhancer_SemenStain");
			go.layer = CondomColor.CharacterLayer();
			Stain created = go.AddComponent<Stain>();
			created.Variant = variant;
			created.Init(point, normal, surface, velocity, size, materials[variant]);
			stains.Add(created);
			Plugin.Log.LogInfo($"Semen Stains: new stain on {what} at {point}, {stains.Count} stains");
			int max = (Plugin.MaxStains != null) ? Plugin.MaxStains.Value : 60;
			while (stains.Count > max)
			{
				if (stains[0] != null)
				{
					UnityEngine.Object.Destroy(stains[0].gameObject);
				}
				stains.RemoveAt(0);
			}
		}

		private static bool EnsureMaterials()
		{
			if (materials != null && materials[0] != null)
			{
				return true;
			}
			if (materialFailed)
			{
				return false;
			}
			try
			{
				if (textures == null || textures[0] == null)
				{
					textures = new Texture2D[Variants];
					for (int i = 0; i < Variants; i++)
					{
						textures[i] = MakeTexture(1000 + i * 37);
					}
				}
				//Glossy: the condom semen's see-through glass shader (shiny, takes a pink tint from the shader); Matte: plain white, no shine
				bool glossy = Plugin.StainLookSetting != null && Plugin.StainLookSetting.Value == StainLook.Glossy;
				Material baseMaterial = glossy ? LiquidMaterial() : null;
				liquidLook = baseMaterial != null;
				if (baseMaterial == null)
				{
					Shader shader = Shader.Find("Sprites/Default");
					if (shader == null)
					{
						Plugin.Log.LogWarning("Semen Stains: no material found for the stains, they are disabled");
						materialFailed = true;
						return false;
					}
					baseMaterial = new Material(shader);
				}
				materials = new Material[Variants];
				for (int i = 0; i < Variants; i++)
				{
					Material material = new Material(baseMaterial);
					material.name = "CondomEnhancer_SemenStain" + i;
					material.mainTexture = textures[i];
					material.mainTextureScale = Vector2.one;
					material.mainTextureOffset = Vector2.zero;
					materials[i] = material;
				}
				ApplyColor();
				Plugin.Log.LogInfo($"Semen Stains: stain material {(liquidLook ? "from the game's semen (" + baseMaterial.shader.name + ")" : "Sprites/Default")}");
				return true;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Semen Stains: " + ex.Message);
				materialFailed = true;
				return false;
			}
		}

		//The semen part (o_gomu_tobinaka) of the game's unused filled condom, with the see-through part's glass ramp (it has none)
		internal static Material LiquidMaterial()
		{
			try
			{
				GameObject prefab = CondomKeeper.LoadFilledPrefab();
				if (prefab == null)
				{
					return null;
				}
				Material semen = null;
				Texture ramp = null;
				foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
				{
					if (renderer.sharedMaterial == null)
					{
						continue;
					}
					if (renderer.name == "o_gomu_tobinaka")
					{
						semen = renderer.sharedMaterial;
					}
					else if (renderer.sharedMaterial.HasProperty("_GlassRamp"))
					{
						ramp = renderer.sharedMaterial.GetTexture("_GlassRamp");
					}
				}
				if (semen == null)
				{
					return null;
				}
				Material material = new Material(semen);
				if (ramp != null && material.HasProperty("_GlassRamp") && material.GetTexture("_GlassRamp") == null)
				{
					material.SetTexture("_GlassRamp", ramp);
				}
				//The normal map is laid out for the condom's UVs, not the stain's
				foreach (string name in new string[2] { "_NormalMap", "_NormalMapN" })
				{
					if (material.HasProperty(name))
					{
						material.SetTexture(name, null);
					}
				}
				return material;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Semen Stains: couldn't use the game's semen material: " + ex.Message);
				return null;
			}
		}

		private static Color baseColor = Color.white;

		private static Color baseShadow = Color.white;

		private static bool baseCaptured;

		/// <summary>
		/// Semen Color × Stain Brightness on the stain materials (existing stains change too: they share them)
		/// </summary>
		internal static void ApplyColor()
		{
			if (materials == null || materials[0] == null)
			{
				return;
			}
			if (!baseCaptured)
			{
				baseCaptured = true;
				if (materials[0].HasProperty("_Color"))
				{
					baseColor = materials[0].GetColor("_Color");
				}
				if (materials[0].HasProperty("_ShadowColor"))
				{
					baseShadow = materials[0].GetColor("_ShadowColor");
				}
			}
			Color semen = (Plugin.SemenColor != null) ? Plugin.SemenColor.Value : Color.white;
			float brightness = (Plugin.StainBrightness != null) ? Plugin.StainBrightness.Value : 1f;
			Color tint = new Color(semen.r * brightness, semen.g * brightness, semen.b * brightness, semen.a);
			foreach (Material material in materials)
			{
				if (material.HasProperty("_Color"))
				{
					Color c = liquidLook ? baseColor : new Color(0.93f, 0.93f, 0.9f, 0.8f);
					material.SetColor("_Color", new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, c.a * tint.a));
				}
				if (liquidLook && material.HasProperty("_ShadowColor"))
				{
					material.SetColor("_ShadowColor", new Color(baseShadow.r * tint.r, baseShadow.g * tint.g, baseShadow.b * tint.b, baseShadow.a));
				}
			}
		}

		/// <summary>
		/// A splat: a soft main blob with a wobbly edge, smaller droplets around it; white, the shape in the alpha
		/// </summary>
		private static Texture2D MakeTexture(int seed)
		{
			const int size = 128;
			System.Random random = new System.Random(seed);
			Func<float> rnd = () => (float)random.NextDouble();
			int blobs = 7 + random.Next(6);
			Vector3[] circles = new Vector3[blobs];
			circles[0] = new Vector3(0.5f, 0.5f, 0.2f + rnd() * 0.04f);
			for (int i = 1; i < blobs; i++)
			{
				float angle = rnd() * Mathf.PI * 2f;
				float distance = (i < 4) ? (0.08f + rnd() * 0.1f) : (0.2f + rnd() * 0.18f);
				float radius = (i < 4) ? (0.08f + rnd() * 0.08f) : (0.015f + rnd() * 0.035f);
				circles[i] = new Vector3(0.5f + Mathf.Cos(angle) * distance, 0.5f + Mathf.Sin(angle) * distance, radius);
			}
			float ox = rnd() * 100f;
			float oy = rnd() * 100f;
			Color32[] pixels = new Color32[size * size];
			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					float u = (x + 0.5f) / size;
					float v = (y + 0.5f) / size;
					float field = 0f;
					foreach (Vector3 c in circles)
					{
						float dx = u - c.x;
						float dy = v - c.y;
						float d = Mathf.Sqrt(dx * dx + dy * dy) / c.z;
						field = Mathf.Max(field, 1f - d);
					}
					float noise = Mathf.PerlinNoise(ox + u * 9f, oy + v * 9f) - 0.5f;
					field += noise * 0.35f;
					float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.18f, field));
					//Thicker in the middle of a blob
					alpha *= 0.55f + 0.45f * Mathf.Clamp01(field * 2.2f);
					//Never touch the texture's edge
					float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
					alpha *= Mathf.Clamp01(edge / 0.04f);
					float shade = 0.92f + 0.08f * Mathf.Clamp01(field * 3f) + noise * 0.05f;
					byte g = (byte)(Mathf.Clamp01(shade) * 255f);
					pixels[y * size + x] = new Color32(g, g, (byte)(Mathf.Clamp01(shade - 0.02f) * 255f), (byte)(alpha * 255f));
				}
			}
			Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
			texture.name = "CondomEnhancer_Stain" + seed;
			texture.wrapMode = TextureWrapMode.Clamp;
			texture.SetPixels32(pixels);
			texture.Apply(true, true);
			return texture;
		}

		/// <summary>
		/// Stain Look changed: new materials, put on the existing stains too
		/// </summary>
		internal static void ChangeLook()
		{
			if (materials != null)
			{
				foreach (Material material in materials)
				{
					if (material != null)
					{
						UnityEngine.Object.Destroy(material);
					}
				}
			}
			materials = null;
			materialFailed = false;
			baseCaptured = false;
			stains.RemoveAll((Stain x) => x == null);
			if (stains.Count == 0 || !EnsureMaterials())
			{
				return;
			}
			foreach (Stain stain in stains)
			{
				Renderer renderer = stain.GetComponent<Renderer>();
				if (renderer != null)
				{
					renderer.sharedMaterial = materials[stain.Variant % Variants];
				}
			}
		}

		internal static int Count
		{
			get
			{
				stains.RemoveAll((Stain x) => x == null);
				return stains.Count;
			}
		}

		/// <summary>
		/// Clear Semen Stains shortcut
		/// </summary>
		internal static void Clear()
		{
			int count = 0;
			foreach (Stain stain in stains)
			{
				if (stain != null)
				{
					UnityEngine.Object.Destroy(stain.gameObject);
					count++;
				}
			}
			stains.Clear();
			tracks.Clear();
			Plugin.Log.LogInfo($"Semen Stains: removed {count} stains");
		}

		internal static void ClearAll()
		{
			foreach (Stain stain in stains)
			{
				if (stain != null)
				{
					UnityEngine.Object.Destroy(stain.gameObject);
				}
			}
			stains.Clear();
			tracks.Clear();
			emitters = new ObiEmitterCtrl[0];
			actors.Clear();
			flying.Clear();
			kinds.Clear();
			MapSurfaces.Clear();
			mapMask = -1;
		}
	}

	/// <summary>
	/// One stain: a grid mesh laid onto the surface around its center, growing with every particle that lands on it
	/// </summary>
	internal class Stain : MonoBehaviour
	{
		internal int Variant;

		private const int Grid = 9;

		private Vector3 center;

		private Vector3 normal;

		private Vector3 axisU;

		private Vector3 axisV;

		private float stretch = 1f;

		private int particles;

		//A Collider, or MapSurfaces.Surface
		private object surface;

		private float radius;

		private bool dirty;

		private float nextBuild;

		private Mesh mesh;

		internal void Init(Vector3 point, Vector3 surfaceNormal, object onSurface, Vector3 velocity, float size, Material material)
		{
			center = point;
			normal = surfaceNormal;
			surface = onSurface;
			//Stretched along the direction it came from (a splash), random otherwise
			Vector3 along = Vector3.ProjectOnPlane(velocity, normal);
			float speed = along.magnitude;
			if (speed > 0.2f)
			{
				axisU = along / speed;
				stretch = 1f + Mathf.Min(0.7f, speed * 0.25f);
			}
			else
			{
				axisU = Vector3.ProjectOnPlane(UnityEngine.Random.onUnitSphere, normal).normalized;
				if (axisU.sqrMagnitude < 0.5f)
				{
					axisU = Vector3.Cross(normal, Vector3.right).normalized;
				}
			}
			axisV = Vector3.Cross(normal, axisU).normalized;
			particles = 1;
			radius = Radius(size);
			transform.position = center;
			mesh = new Mesh();
			mesh.name = "CondomEnhancer_SemenStain";
			mesh.MarkDynamic();
			gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer renderer = gameObject.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = material;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			Build();
		}

		private float Radius(float size)
		{
			return Mathf.Min(0.11f, 0.018f + 0.007f * Mathf.Sqrt(particles)) * size;
		}

		/// <summary>
		/// A particle landing close by (same surface, same facing) makes this stain grow
		/// </summary>
		internal bool TryAdd(Vector3 point, Vector3 pointNormal, object onSurface, float size)
		{
			if (!ReferenceEquals(onSurface, surface) || Vector3.Dot(pointNormal, normal) < 0.8f)
			{
				return false;
			}
			Vector3 offset = point - center;
			if (ReferenceEquals(surface, MapSurfaces.Surface) && Mathf.Abs(offset.y) > 0.05f)
			{
				return false;
			}
			float reach = radius * 0.9f + 0.01f;
			if (offset.sqrMagnitude > reach * reach)
			{
				return false;
			}
			particles++;
			if (particles < 400)
			{
				center += offset / particles;
			}
			float r = Radius(size);
			if (r > radius + 0.001f)
			{
				radius = r;
				dirty = true;
			}
			return true;
		}

		private void Update()
		{
			if (dirty && Time.time >= nextBuild)
			{
				dirty = false;
				Build();
			}
		}

		private void Build()
		{
			System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
			try
			{
				BuildMesh();
			}
			finally
			{
				SemenStains.CountBuild(watch.Elapsed.TotalMilliseconds);
			}
		}

		private void BuildMesh()
		{
			nextBuild = Time.time + 0.1f;
			transform.position = center;
			Vector3[] vertices = new Vector3[Grid * Grid];
			Vector3[] normals = new Vector3[Grid * Grid];
			Vector2[] uvs = new Vector2[Grid * Grid];
			bool[] valid = new bool[Grid * Grid];
			float ru = radius * stretch;
			float rv = radius;
			for (int y = 0; y < Grid; y++)
			{
				for (int x = 0; x < Grid; x++)
				{
					int i = y * Grid + x;
					float u = (float)x / (Grid - 1);
					float v = (float)y / (Grid - 1);
					uvs[i] = new Vector2(u, v);
					Vector3 point = center + axisU * ((u - 0.5f) * 2f * ru) + axisV * ((v - 0.5f) * 2f * rv);
					float lift = 0.04f + radius * 0.5f;
					if (ReferenceEquals(surface, MapSurfaces.Surface))
					{
						//On the height map: each vertex at the height under it, if that is the same surface (not the floor past the bed's edge)
						if (MapSurfaces.HeightAt(point.x, point.z, out float top) && Mathf.Abs(top - center.y) < 0.08f)
						{
							Vector3 n = MapSurfaces.NormalAt(point.x, point.z);
							vertices[i] = transform.InverseTransformPoint(new Vector3(point.x, top + 0.003f, point.z));
							normals[i] = transform.InverseTransformDirection(n);
							valid[i] = true;
						}
						else
						{
							vertices[i] = transform.InverseTransformPoint(point);
							normals[i] = transform.InverseTransformDirection(normal);
						}
					}
					else if (SemenStains.CastMap(point + normal * lift, -normal, lift * 2f, out RaycastHit hit) && Vector3.Dot(hit.normal, normal) > 0.4f)
					{
						vertices[i] = transform.InverseTransformPoint(hit.point + hit.normal * 0.002f);
						normals[i] = transform.InverseTransformDirection(hit.normal);
						valid[i] = true;
					}
					else
					{
						vertices[i] = transform.InverseTransformPoint(point);
						normals[i] = transform.InverseTransformDirection(normal);
					}
				}
			}
			List<int> triangles = new List<int>();
			for (int y = 0; y < Grid - 1; y++)
			{
				for (int x = 0; x < Grid - 1; x++)
				{
					int a = y * Grid + x;
					int b = a + 1;
					int c = a + Grid;
					int d = c + 1;
					//Clockwise seen from the normal's side (Unity's front face)
					if (valid[a] && valid[b] && valid[c])
					{
						triangles.Add(a);
						triangles.Add(b);
						triangles.Add(c);
					}
					if (valid[b] && valid[d] && valid[c])
					{
						triangles.Add(b);
						triangles.Add(d);
						triangles.Add(c);
					}
				}
			}
			mesh.Clear();
			mesh.vertices = vertices;
			mesh.normals = normals;
			mesh.uv = uvs;
			mesh.SetTriangles(triangles, 0);
			mesh.RecalculateTangents();
			mesh.RecalculateBounds();
		}

		private void OnDestroy()
		{
			if (mesh != null)
			{
				UnityEngine.Object.Destroy(mesh);
			}
		}
	}
}
