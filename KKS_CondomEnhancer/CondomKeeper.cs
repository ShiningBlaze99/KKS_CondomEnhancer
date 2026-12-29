using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace KKS_CondomEnhancer
{
	/// <summary>
	/// How the game handles condoms (Assembly-CSharp):
	/// - ObiEmitterCtrl.Play starts a shot; for the condom emitter (isCondom) its coroutine instantiates objCondom,
	///   pushes it with SetRigidForce and stores it in shotCondom.
	/// - ObiCtrl.Clear (next action) destroys every emitter's shotCondom: Keep Used Condoms takes them out of the emitters first,
	///   so they stay (KeptCondom handles their physics), and removes the oldest above Max Kept Condoms.
	/// - Each position loads its condom data in ObiFluidManager.LoadCondomInfo(paramMale.fileCondomCtrl); positions without one
	///   (ksPlug's pose selector) load nothing and shoot nothing: Shoot Condom fills the data/model in, or shoots one itself.
	/// - Pulling out after cumming inside with a condom (isInsideFinishCondom): once the Pull animation is over,
	///   Remove Condom drops a condom from the emitter tip and turns the condom off (button, flag, model on the male).
	/// Ported from KKS_HSceneOptions 0.x (recovered from its compiled DLL, so the original comments are lost).
	/// </summary>
	internal static class CondomKeeper
	{
		private static readonly List<KeptCondom> kept = new List<KeptCondom>();

		//Condoms taken off when pulling out (DropWornCondom), which KeptCondom must not stick to a bone
		private static readonly HashSet<int> droppedOff = new HashSet<int>();

		internal static bool WasDroppedOff(GameObject condom)
		{
			return condom != null && droppedOff.Contains(condom.GetInstanceID());
		}

		internal static ObiCtrl obiCtrl;

		private static GameObject condomPrefab;

		private static string lastAnim;

		private static bool pullingWithCondom;

		private static string lastCondomFile;

		private static ObiEmitterCtrl pendingEmitter;

		private static float pendingTime;

		private static bool shootPending;

		private static float shootTime;

		private const float ShootDelay = 0.6f;

		internal static bool PositionChanging { get; private set; }

		[HarmonyPrefix]
		[HarmonyPatch(typeof(ObiCtrl), "Clear")]
		public static void ObiClearPre(ObiCtrl __instance)
		{
			if (__instance != null)
			{
				obiCtrl = __instance;
			}
			if (__instance == null || Plugin.KeepUsedCondoms == null || !Plugin.KeepUsedCondoms.Value)
			{
				return;
			}
			try
			{
				Traverse traverse = Traverse.Create(__instance);
				ObiFluidCtrl value = traverse.Field("obiFluidCtrlObj").GetValue<ObiFluidCtrl>();
				string[] array = new string[3] { "obiFluidCtrlMale", "obiFluidCtrlFemale", null };
				foreach (string text in array)
				{
					ObiFluidCtrl[] array2 = ((text != null) ? traverse.Field(text).GetValue<ObiFluidCtrl[]>() : new ObiFluidCtrl[1] { value });
					if (array2 == null)
					{
						continue;
					}
					ObiFluidCtrl[] array3 = array2;
					for (int j = 0; j < array3.Length; j++)
					{
						ObiEmitterCtrl[] array4 = array3[j]?.ObiEmitterCtrls;
						if (array4 == null)
						{
							continue;
						}
						ObiEmitterCtrl[] array5 = array4;
						foreach (ObiEmitterCtrl obiEmitterCtrl in array5)
						{
							if (!(obiEmitterCtrl == null))
							{
								if (obiEmitterCtrl.isCondom && Traverse.Create(obiEmitterCtrl).Field("coroutineNow").GetValue() != null)
								{
									Plugin.Verbose("Keep Used Condoms: the game cleared before its condom was shot (" + obiEmitterCtrl.name + "), anim " + Plugin.flags?.nowAnimStateName);
								}
								if (!(obiEmitterCtrl.shotCondom == null))
								{
									GameObject shotCondom = obiEmitterCtrl.shotCondom;
									obiEmitterCtrl.shotCondom = null;
									Keep(shotCondom);
								}
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Keep Used Condoms: " + ex.Message);
			}
		}

		[HarmonyPostfix]
		[HarmonyPatch(typeof(ObiCtrl), "GomuAwake")]
		public static void GomuAwakePost(ObiCtrl __instance, List<GameObject> hitTop, List<ParentObjectCtrl> hitObj, ItemObject item)
		{
			obiCtrl = __instance;
			if (kept.Count == 0)
			{
				return;
			}
			foreach (KeptCondom item2 in kept)
			{
				if (!(item2 == null))
				{
					try
					{
						item2.SetTouched(item2.Gomu != null && item2.Gomu.HitItem(hitTop, hitObj, item));
					}
					catch (Exception)
					{
						item2.SetTouched(touched: false);
					}
				}
			}
		}

		//HSceneProc / VRHScene.ChangeAnimator and GotoPointMoveScene: patched by name in Plugin.Awake (the class differs in VR)
		public static void ChangeAnimatorPre(object __instance)
		{
			Plugin.SetScene(__instance);
			ReleaseAll();
		}

		public static void GotoPointMoveScenePre(object __instance)
		{
			Plugin.SetScene(__instance);
			ReleaseAll();
		}

		public static Exception PositionChangeFinalizer(Exception __exception)
		{
			PositionChanging = false;
			return __exception;
		}

		private static void ReleaseAll()
		{
			PositionChanging = true;
			foreach (KeptCondom item in kept)
			{
				if (item != null)
				{
					item.ReleaseFromBody();
				}
			}
		}

		[HarmonyPrefix]
		[HarmonyPatch(typeof(ObiEmitterCtrl), "Play")]
		public static void EmitterPlayPre(ObiEmitterCtrl __instance)
		{
			if (__instance != null && !__instance.isCondom)
			{
				SemenStains.OnShot(__instance);
			}
			else if (__instance != null && __instance.isCondom && WornFill.Fills > 0)
			{
				WornFill.GameShootUntil = Time.time + 3f;
			}
			if (__instance != null && __instance.isCondom && Plugin.ShootMissingCondom != null && Plugin.ShootMissingCondom.Value)
			{
				FillMissingCondom(__instance);
				pendingEmitter = __instance;
				pendingTime = Time.time + 0.4f;
			}
			if (Plugin.KeepUsedCondoms != null && Plugin.KeepUsedCondoms.Value && __instance != null)
			{
				Plugin.Verbose($"Keep Used Condoms: the game shoots ({__instance.name}), condom {__instance.isCondom}, flag condom {Plugin.flags?.isCondom}, anim {Plugin.flags?.nowAnimStateName}");
			}
		}

		[HarmonyPostfix]
		[HarmonyPatch(typeof(ObiEmitterCtrl), "SetRigidForce")]
		public static void SetRigidForcePost(ObiEmitterCtrl __instance, Rigidbody __0)
		{
			if (__instance?.objCondom != null)
			{
				condomPrefab = __instance.objCondom;
			}
			//Cumming outside with a condom that was already filled inside: the game shoots its flat condom, swap it for the filled one
			//(and the condom is then empty, so turning it off drops nothing more)
			if (!replacingShot && __instance != null && __0 != null && __instance.shotCondom != null && __instance.shotCondom == __0.gameObject && WornFill.Fills > 0)
			{
				if (Plugin.FilledCondomAfterInside != null && Plugin.FilledCondomAfterInside.Value)
				{
					SwapForFilled(__instance);
				}
				WornFill.Fills = 0;
			}
			//The game's condom shot when cumming outside: same color as the worn one right away (it was only colored when kept, at the next action)
			if (__instance?.shotCondom != null)
			{
				CondomColor.TintNew(__instance.shotCondom);
			}
			if (Plugin.KeepUsedCondoms != null && Plugin.KeepUsedCondoms.Value && __instance?.shotCondom != null)
			{
				Plugin.Verbose($"Keep Used Condoms: the game shot a condom at {__instance.shotCondom.transform.position}");
			}
		}

		private static bool replacingShot;

		private static void SwapForFilled(ObiEmitterCtrl emitter)
		{
			try
			{
				GameObject filledModel = FilledPrefab(emitter);
				if (filledModel == null)
				{
					return;
				}
				GameObject old = emitter.shotCondom;
				GameObject condom = UnityEngine.Object.Instantiate(filledModel);
				condom.name = filledModel.name;
				MatchShotCondom(condom);
				condom.transform.SetParent(old.transform.parent, worldPositionStays: false);
				condom.transform.SetPositionAndRotation(old.transform.position, old.transform.rotation);
				Rigidbody body = condom.GetComponent<Rigidbody>();
				if (body != null)
				{
					body.isKinematic = false;
					body.velocity = Vector3.zero;
					replacingShot = true;
					try
					{
						AccessTools.Method(typeof(ObiEmitterCtrl), "SetRigidForce")?.Invoke(emitter, new object[1] { body });
					}
					finally
					{
						replacingShot = false;
					}
					body.WakeUp();
				}
				emitter.shotCondom = condom;
				UnityEngine.Object.Destroy(old);
				Plugin.Log.LogInfo($"Shoot Condom: the condom was filled inside ({WornFill.Fills} time(s)), shot the filled model instead");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Shoot Condom: couldn't shoot the filled model: " + ex.Message);
			}
		}

		private static void Keep(GameObject condom)
		{
			if (!(condom.GetComponent<KeptCondom>() != null))
			{
				condom.transform.SetParent(null, worldPositionStays: true);
				CondomColor.TintNew(condom);
				KeptCondom keptCondom = condom.AddComponent<KeptCondom>();
				keptCondom.floorY = FloorHeight(condom.transform.position.y);
				kept.Add(keptCondom);
				Plugin.Verbose($"Keep Used Condoms: kept a condom at {condom.transform.position} ({kept.Count} kept)");
				TrimToMax();
			}
		}

		private static float FloorHeight(float fallback)
		{
			float num = float.MaxValue;
			List<ChaControl>[] array = new List<ChaControl>[2]
			{
				Plugin.lstFemale,
				Plugin.lstMale
			};
			foreach (List<ChaControl> list in array)
			{
				if (list == null)
				{
					continue;
				}
				foreach (ChaControl item in list)
				{
					if (item != null)
					{
						num = Mathf.Min(num, item.transform.position.y);
					}
				}
			}
			if (num != float.MaxValue)
			{
				return num;
			}
			return fallback - 2f;
		}

		private static void TrimToMax()
		{
			kept.RemoveAll((KeptCondom x) => x == null);
			int num = ((Plugin.MaxKeptCondoms != null) ? Math.Max(1, Plugin.MaxKeptCondoms.Value) : 5);
			while (kept.Count > num)
			{
				KeptCondom keptCondom = kept[0];
				kept.RemoveAt(0);
				if (keptCondom != null)
				{
					UnityEngine.Object.Destroy(keptCondom.gameObject);
				}
			}
		}

		private static void CheckPullOut()
		{
			string text = Plugin.flags?.nowAnimStateName;
			if (text == lastAnim)
			{
				return;
			}
			string text2 = lastAnim;
			lastAnim = text;
			switch (text)
			{
			case "M_OUT_Start":
			case "A_M_OUT_Start":
				shootPending = Plugin.ShootMissingCondom != null && Plugin.ShootMissingCondom.Value && Plugin.flags.isCondom && !PositionShootsOutside();
				shootTime = Time.time + 0.6f;
				if (shootPending)
				{
					Plugin.Verbose("Shoot Condom: this position has no condom shot of its own, the plugin will shoot it");
				}
				break;
			case "OUT_A":
			case "A_OUT_A":
				switch (text2)
				{
				case "M_OUT_Loop":
				case "A_M_OUT_Loop":
				case "M_OUT_Start":
				case "A_M_OUT_Start":
					if (Plugin.ShootMissingCondom != null && Plugin.ShootMissingCondom.Value && Plugin.flags.isCondom)
					{
						shootPending = false;
						pendingEmitter = null;
						Plugin.Log.LogInfo("Shoot Condom: the game didn't shoot the condom, the plugin shoots it");
						DropWornCondom(shoot: true);
					}
					break;
				}
				break;
			}
			if (text == "Pull" || text == "A_Pull")
			{
				pullingWithCondom = WornFill.Removal == FilledCondomRemoval.WhenPullingOut && Plugin.flags.isCondom && Plugin.flags.isInsideFinishCondom;
			}
			else if (pullingWithCondom && (text2 == "Pull" || text2 == "A_Pull"))
			{
				pullingWithCondom = false;
				shootPending = false;
				DropWornCondom();
			}
		}

		private static Transform EmitterTip(ObiEmitterCtrl emitter)
		{
			if (!(Traverse.Create(emitter).Field("obiEmitters").GetValue() is IList list) || list.Count <= 0 || !(list[0] is Component component) || !(component != null))
			{
				return null;
			}
			return component.transform;
		}

		private static void TakeOffCondom()
		{
			try
			{
				HSprite hSprite = UnityEngine.Object.FindObjectOfType<HSprite>();
				if (hSprite != null)
				{
					switch (Plugin.flags.mode)
					{
					case HFlag.EMode.sonyu:
						hSprite.SetCondom(_isOn: false);
						break;
					case HFlag.EMode.sonyu3P:
						hSprite.SetCondom3P(_isOn: false);
						break;
					case HFlag.EMode.sonyu3PMMF:
						hSprite.SetCondom3PDark(_isOn: false);
						break;
					}
				}
				else
				{
					Plugin.Log.LogInfo("Remove Condom: the H menu wasn't found, the condom button may still show it on");
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Remove Condom: couldn't update the condom button: " + ex.Message);
			}
			Plugin.flags.isCondom = false;
			Plugin.RefreshCharacters();
			int hidden = 0;
			if (Plugin.lstMale != null)
			{
				foreach (ChaControl item in Plugin.lstMale)
				{
					if (item != null && item.chaFile?.status != null)
					{
						//ChaControl.UpdateVisible (every LateUpdate) shows the condom on the penis (S_GOMU) from this
						item.chaFile.status.visibleGomu = false;
						hidden++;
					}
				}
			}
			if (hidden == 0)
			{
				Plugin.Log.LogWarning("Remove Condom: the male wasn't found, the condom may still show on him");
			}
			else
			{
				Plugin.Verbose($"Remove Condom: condom model hidden on {hidden} male");
			}
		}

		[HarmonyPrefix]
		[HarmonyPatch(typeof(ObiFluidManager), "LoadCondomInfo")]
		public static void LoadCondomInfoPre(ref string fileName)
		{
			if (!string.IsNullOrEmpty(fileName))
			{
				lastCondomFile = fileName;
			}
			else if (Plugin.ShootMissingCondom != null && Plugin.ShootMissingCondom.Value)
			{
				string text = lastCondomFile ?? AnyCondomFile();
				if (string.IsNullOrEmpty(text))
				{
					Plugin.Log.LogInfo("Shoot Condom: this position has no condom data, and no other was found");
					return;
				}
				fileName = text;
				Plugin.Verbose("Shoot Condom: this position has no condom data, using " + text);
			}
		}

		private static string AnyCondomFile()
		{
			try
			{
				UnityEngine.Object hScene = UnityEngine.Object.FindObjectOfType(Plugin.SceneType);
				if (hScene == null || !(Traverse.Create(hScene).Field("lstAnimInfo").GetValue() is IEnumerable enumerable))
				{
					return null;
				}
				foreach (object item in enumerable)
				{
					if (!(item is IEnumerable enumerable2))
					{
						continue;
					}
					foreach (object item2 in enumerable2)
					{
						object obj = ((item2 != null) ? Traverse.Create(item2).Field("paramMale").GetValue() : null);
						string text = ((obj != null) ? Traverse.Create(obj).Field("fileCondomCtrl").GetValue<string>() : null);
						if (!string.IsNullOrEmpty(text))
						{
							return text;
						}
					}
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Shoot Condom: " + ex.Message);
			}
			return null;
		}

		private static void FillMissingCondom(ObiEmitterCtrl emitter)
		{
			try
			{
				ObiFluidManager obiFluidManager = Traverse.Create(emitter).Field("manager").GetValue() as ObiFluidManager;
				if (obiFluidManager == null && obiCtrl != null)
				{
					obiFluidManager = Traverse.Create(obiCtrl).Field("obiManager").GetValue() as ObiFluidManager;
				}
				if (obiFluidManager == null)
				{
					Plugin.Log.LogInfo("Shoot Condom: the game's fluid manager wasn't found");
					return;
				}
				Dictionary<int, ObiFluidManager.CondomeInfo> condomInfo = obiFluidManager.CondomInfo;
				if (condomInfo == null || condomInfo.Count == 0)
				{
					Plugin.Log.LogInfo("Shoot Condom: the game has no condom data loaded");
					return;
				}
				if (!condomInfo.ContainsKey(emitter.CondomID))
				{
					Plugin.Verbose($"Shoot Condom: no condom data {emitter.CondomID} for this position, using {condomInfo.Keys.First()}");
					emitter.CondomID = condomInfo.Keys.First();
				}
				if (emitter.objCondom == null)
				{
					emitter.objCondom = condomInfo[emitter.CondomID].GetCondom();
					Plugin.Verbose("Shoot Condom: no condom model for this position, using the game's (" + emitter.objCondom?.name + ")");
				}
				if (emitter.objCondom != null)
				{
					condomPrefab = emitter.objCondom;
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Shoot Condom: " + ex.Message);
			}
		}

		/// <summary>
		/// Filled Condom Comes Off = When Condom Turned Off: the condom was just turned off after cumming inside
		/// </summary>
		internal static void DropFilledCondom()
		{
			DropWornCondom(manual: true);
		}

		/// <summary>
		/// The camera the player looks through: Camera.main, else (VR) the enabled stereo camera drawing to the screen with the highest depth
		/// </summary>
		internal static Camera ViewCamera()
		{
			Camera main = Camera.main;
			if (main != null && main.isActiveAndEnabled && main.targetTexture == null)
			{
				return main;
			}
			Camera best = null;
			foreach (Camera camera in Camera.allCameras)
			{
				if (camera == null || !camera.isActiveAndEnabled || camera.targetTexture != null)
				{
					continue;
				}
				if (best == null || (camera.stereoEnabled && !best.stereoEnabled) || (camera.stereoEnabled == best.stereoEnabled && camera.depth > best.depth))
				{
					best = camera;
				}
			}
			return best;
		}

		/// <summary>
		/// Throw Filled Condom: off it goes the way the player looks (flat, a little to the side at random), in an arc that clears the bodies;
		/// the throw is shortened where the surface map shows something taller in the way (a wall, a wardrobe)
		/// </summary>
		private static bool Throw(Rigidbody body, Vector3 start)
		{
			Camera camera = ViewCamera();
			if (camera == null)
			{
				return false;
			}
			Vector3 dir = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
			if (dir.sqrMagnitude < 0.01f)
			{
				//Looking straight down: the camera's up is where the view goes
				dir = Vector3.ProjectOnPlane(camera.transform.up, Vector3.up);
			}
			if (dir.sqrMagnitude < 0.01f)
			{
				return false;
			}
			dir = Quaternion.Euler(0f, UnityEngine.Random.Range(-20f, 20f), 0f) * dir.normalized;
			//Thrown from in front of and below the male's head (from the penis it gets stuck between the two bodies)
			Transform head = MaleHead();
			Vector3 from = (head != null) ? head.position : camera.transform.position;
			start = from + dir * 0.25f + Vector3.down * 0.2f;
			body.position = start;
			body.transform.position = start;
			ThrowGrace.Begin(body.gameObject, 0.5f);
			float distance = ((Plugin.ThrowDistance != null) ? Plugin.ThrowDistance.Value : 0.8f) * UnityEngine.Random.Range(0.85f, 1.15f);
			float g = Mathf.Max(1f, -Physics.gravity.y);
			float vy = Mathf.Sqrt(2f * g * 0.35f);
			float time = 2f * vy / g;
			//Shorten the throw before anything taller than the arc
			for (int i = 1; i <= 12; i++)
			{
				float f = i / 12f;
				float t = time * f;
				Vector3 p = start + dir * (distance * f);
				float y = start.y + vy * t - 0.5f * g * t * t;
				if (MapSurfaces.HeightAt(p.x, p.z, out float h) && h > y + 0.02f)
				{
					distance = Mathf.Max(0.15f, distance * (f - 1f / 12f));
					break;
				}
			}
			body.velocity = dir * (distance / time) + Vector3.up * vy;
			body.angularVelocity = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(4f, 9f);
			Plugin.Log.LogInfo($"Remove Condom: thrown {distance:0.00} m toward {dir} (the view of {camera.name})");
			return true;
		}

		private static Transform MaleHead()
		{
			if (Plugin.lstMale == null)
			{
				return null;
			}
			foreach (ChaControl male in Plugin.lstMale)
			{
				if (male == null)
				{
					continue;
				}
				foreach (Transform t in male.GetComponentsInChildren<Transform>(true))
				{
					if (t.name == "cf_j_head")
					{
						return t;
					}
				}
			}
			return null;
		}

		private static void DropWornCondom(bool shoot = false, ObiEmitterCtrl from = null, bool manual = false)
		{
			try
			{
				if (obiCtrl == null)
				{
					Plugin.Log.LogInfo("Remove Condom: the game's fluid controller wasn't found");
					return;
				}
				Traverse traverse = Traverse.Create(obiCtrl);
				List<ObiEmitterCtrl> list = new List<ObiEmitterCtrl>();
				string[] array = new string[2] { "obiFluidCtrlMale", "obiFluidCtrlFemale" };
				foreach (string name in array)
				{
					ObiFluidCtrl[] value = traverse.Field(name).GetValue<ObiFluidCtrl[]>();
					if (value != null)
					{
						list.AddRange(from x in value.Where((ObiFluidCtrl x) => x != null && x.ObiEmitterCtrls != null).SelectMany((ObiFluidCtrl x) => x.ObiEmitterCtrls)
							where x != null
							select x);
					}
				}
				foreach (ObiEmitterCtrl item in list)
				{
					if (item.objCondom != null)
					{
						condomPrefab = item.objCondom;
					}
				}
				ObiEmitterCtrl obiEmitterCtrl = ((from != null && EmitterTip(from) != null) ? from : (list.FirstOrDefault((ObiEmitterCtrl x) => x.objCondom != null && EmitterTip(x) != null) ?? ((condomPrefab != null) ? list.FirstOrDefault((ObiEmitterCtrl x) => EmitterTip(x) != null) : null)));
				if (obiEmitterCtrl == null)
				{
					Plugin.Log.LogInfo($"Remove Condom: no condom to drop for this position ({list.Count} emitters, {list.Count((ObiEmitterCtrl x) => x.objCondom != null)} with a condom)");
					return;
				}
				if (obiEmitterCtrl.objCondom == null && condomPrefab == null)
				{
					FillMissingCondom(obiEmitterCtrl);
				}
				Transform transform = EmitterTip(obiEmitterCtrl);
				GameObject gameObject = ((obiEmitterCtrl.objCondom != null) ? obiEmitterCtrl.objCondom : condomPrefab);
				bool filled = false;
				if (((!shoot && from == null) || WornFill.Fills > 0) && Plugin.FilledCondomAfterInside != null && Plugin.FilledCondomAfterInside.Value)
				{
					GameObject filledModel = FilledPrefab(obiEmitterCtrl);
					if (filledModel != null)
					{
						gameObject = filledModel;
						filled = true;
					}
				}
				GameObject gameObject2 = UnityEngine.Object.Instantiate(gameObject);
				gameObject2.name = gameObject.name;
				if (filled)
				{
					MatchShotCondom(gameObject2);
				}
				CondomColor.TintNew(gameObject2);
				if (Traverse.Create(obiEmitterCtrl).Field("manager").GetValue() is Component component && component != null)
				{
					gameObject2.transform.SetParent(component.transform, worldPositionStays: false);
				}
				gameObject2.transform.SetPositionAndRotation(transform.position, transform.rotation);
				Rigidbody component2 = gameObject2.GetComponent<Rigidbody>();
				if (component2 != null)
				{
					component2.isKinematic = false;
					component2.velocity = Vector3.zero;
					if (shoot)
					{
						AccessTools.Method(typeof(ObiEmitterCtrl), "SetRigidForce")?.Invoke(obiEmitterCtrl, new object[1] { component2 });
					}
					component2.WakeUp();
				}
				if (obiEmitterCtrl.shotCondom != null)
				{
					if (Plugin.KeepUsedCondoms.Value)
					{
						GameObject shotCondom = obiEmitterCtrl.shotCondom;
						obiEmitterCtrl.shotCondom = null;
						Keep(shotCondom);
					}
					else
					{
						UnityEngine.Object.Destroy(obiEmitterCtrl.shotCondom);
					}
				}
				if (!shoot && from == null && Plugin.KeepUsedCondoms != null && Plugin.KeepUsedCondoms.Value)
				{
					//Taken off when pulling out: it just falls. Keep it now instead of at the game's next Clear (by then it may lie by a foot
					//and get stuck to that bone, sticking through the floor), and never stick it to a bone
					droppedOff.Add(gameObject2.GetInstanceID());
					Keep(gameObject2);
					bool thrown = false;
					if (manual && Plugin.ThrowFilledCondom != null && Plugin.ThrowFilledCondom.Value && component2 != null)
					{
						thrown = Throw(component2, transform.position);
					}
					if (!thrown)
					{
						gameObject2.GetComponent<KeptCondom>()?.PushAside();
					}
				}
				else
				{
					obiEmitterCtrl.shotCondom = gameObject2;
				}
				if (from != null)
				{
					from.isCondom = false;
				}
				else
				{
					TakeOffCondom();
				}
				WornFill.Fills = 0;
				Plugin.Log.LogInfo(shoot ? $"Shoot Condom: shot a condom at {transform.position} for a position without its own" : $"Remove Condom: the condom came off at {transform.position}" + (filled ? " (filled model)" : ""));
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Remove Condom: " + ex.Message);
			}
		}

		/// <summary>
		/// The game has an unused filled condom in the same bundle as the one it shoots (h/common/01.unity3d):
		/// p_gomu_tobi_a = see-through o_gomu_tobi + the semen inside (o_gomu_tobinaka), skinned on 4 bones with a DynamicBone,
		/// a CapsuleCollider and a Rigidbody, but no GomuCollision (the game's touch check).
		/// </summary>
		private const string FilledAsset = "p_gomu_tobi_a";

		private static GameObject filledPrefab;

		private const int ShotCondomLayer = 25;

		private static bool filledFailed;

		private static GameObject FilledPrefab(ObiEmitterCtrl emitter)
		{
			if (filledPrefab != null)
			{
				return filledPrefab;
			}
			if (filledFailed)
			{
				return null;
			}
			string bundle = "h/common/01.unity3d";
			string manifest = "add01";
			try
			{
				ObiFluidManager obiFluidManager = Traverse.Create(emitter).Field("manager").GetValue() as ObiFluidManager;
				if (obiFluidManager?.CondomInfo != null && obiFluidManager.CondomInfo.TryGetValue(emitter.CondomID, out ObiFluidManager.CondomeInfo info) && info != null && !string.IsNullOrEmpty(info.bundle))
				{
					bundle = info.bundle;
					manifest = info.manifest;
				}
			}
			catch (Exception)
			{
			}
			try
			{
				filledPrefab = LoadPrefab(bundle, FilledAsset, manifest);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Remove Condom: couldn't load the filled condom model: " + ex.Message);
			}
			if (filledPrefab == null)
			{
				filledFailed = true;
				Plugin.Log.LogWarning($"Remove Condom: the filled condom model ({FilledAsset} in {bundle}) wasn't found, using the usual one");
			}
			else
			{
				Plugin.Verbose($"Remove Condom: loaded the filled condom model ({FilledAsset} from {bundle}, {manifest})");
			}
			return filledPrefab;
		}

		/// <summary>
		/// The filled condom model from its usual bundle, without an emitter (Semen Stains takes its semen material)
		/// </summary>
		internal static GameObject LoadFilledPrefab()
		{
			if (filledPrefab != null || filledFailed)
			{
				return filledPrefab;
			}
			try
			{
				filledPrefab = LoadPrefab("h/common/01.unity3d", FilledAsset, "add01");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Semen Stains: couldn't load the filled condom model: " + ex.Message);
			}
			return filledPrefab;
		}

		//Same calls as ObiFluidManager.CondomeInfo.GetCondom; kept in its own method so a missing API only fails here
		private static GameObject LoadPrefab(string bundle, string asset, string manifest)
		{
			GameObject result = CommonLib.LoadAsset<GameObject>(bundle, asset, false, manifest, true);
			AssetBundleManager.UnloadAssetBundle(bundle, true, manifest, false);
			return result;
		}

		//Make the filled model behave like the game's shot condom: same rigidbody settings and the game's touch check
		private static void MatchShotCondom(GameObject condom)
		{
			try
			{
				//p_gomu_tobi is on layer 25, which collides with the maps; p_gomu_tobi_a is on 11 and falls through the floor.
				//Only the root has colliders, the meshes keep their own layer
				if (condomPrefab != null)
				{
					condom.layer = condomPrefab.layer;
				}
				else
				{
					condom.layer = ShotCondomLayer;
				}
				//Its CapsuleCollider (radius 0.02, length 0.23 along Z, center z -0.08) rolls away on the floor:
				//use a flat box of the same size instead (a used condom lies flat), like the game's condom uses boxes
				CapsuleCollider capsule = condom.GetComponent<CapsuleCollider>();
				if (capsule != null)
				{
					BoxCollider box = condom.AddComponent<BoxCollider>();
					box.center = capsule.center;
					box.size = new Vector3(capsule.radius * 2f, capsule.radius * 1.2f, capsule.height);
					box.sharedMaterial = capsule.sharedMaterial;
					UnityEngine.Object.DestroyImmediate(capsule);
				}
				Rigidbody rigidbody = condom.GetComponent<Rigidbody>();
				if (rigidbody != null)
				{
					rigidbody.interpolation = RigidbodyInterpolation.Extrapolate;
					rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
					rigidbody.angularDrag = 5f;
				}
				if (condom.GetComponent<GomuCollision>() == null)
				{
					condom.AddComponent<GomuCollision>();
				}
				MatchWornLook(condom);
				SoftenDynamicBone(condom);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Remove Condom: " + ex.Message);
			}
		}

		/// <summary>
		/// The filled model's materials were never tuned (it's unused): it shows much darker than the condom worn on the penis.
		/// - The see-through part (o_gomu_tobi, c_m_gomu_tobi) takes the worn condom's material settings (same look), keeping its own textures.
		/// - The semen inside (o_gomu_tobinaka, c_m_gomunaka) has no _GlassRamp: it gets the see-through part's.
		/// Material instances only; the game's assets are not changed.
		/// </summary>
		private static readonly string[] KeepOwn = new string[4] { "_MainTex", "_NormalMap", "_texcoord", "_NormalMapN" };

		private static void MatchWornLook(GameObject condom)
		{
			Material worn = WornCondomMaterial();
			Texture ramp = null;
			foreach (Renderer renderer in condom.GetComponentsInChildren<Renderer>(true))
			{
				Material material = renderer.material;
				if (material == null || renderer.name != "o_gomu_tobi")
				{
					continue;
				}
				if (worn != null)
				{
					Plugin.Log.LogInfo($"Remove Condom: filled condom look from the worn one ({worn.name}, shader {worn.shader?.name}; was {material.name}, shader {material.shader?.name})");
					Dictionary<string, Texture> own = new Dictionary<string, Texture>();
					Dictionary<string, Vector4> ownST = new Dictionary<string, Vector4>();
					foreach (string name in KeepOwn)
					{
						if (material.HasProperty(name))
						{
							own[name] = material.GetTexture(name);
							ownST[name] = new Vector4(material.GetTextureScale(name).x, material.GetTextureScale(name).y, material.GetTextureOffset(name).x, material.GetTextureOffset(name).y);
						}
					}
					if (worn.shader == material.shader)
					{
						material.CopyPropertiesFromMaterial(worn);
						material.shaderKeywords = worn.shaderKeywords;
						material.renderQueue = worn.renderQueue;
					}
					else
					{
						foreach (string name in new string[6] { "_Color", "_Color4", "_ShadowColor", "_ShadowColor2", "_LightColor", "_SpecularColor" })
						{
							if (worn.HasProperty(name) && material.HasProperty(name))
							{
								material.SetColor(name, worn.GetColor(name));
							}
						}
					}
					foreach (KeyValuePair<string, Texture> item in own)
					{
						material.SetTexture(item.Key, item.Value);
						material.SetTextureScale(item.Key, new Vector2(ownST[item.Key].x, ownST[item.Key].y));
						material.SetTextureOffset(item.Key, new Vector2(ownST[item.Key].z, ownST[item.Key].w));
					}
				}
				if (material.HasProperty("_GlassRamp"))
				{
					ramp = material.GetTexture("_GlassRamp");
				}
			}
			foreach (Renderer renderer in condom.GetComponentsInChildren<Renderer>(true))
			{
				if (renderer.name != "o_gomu_tobinaka")
				{
					continue;
				}
				Material material = renderer.material;
				if (material != null && ramp != null && material.HasProperty("_GlassRamp") && material.GetTexture("_GlassRamp") == null)
				{
					material.SetTexture("_GlassRamp", ramp);
				}
			}
			if (worn == null)
			{
				Plugin.Verbose("Remove Condom: the worn condom's material wasn't found, the filled condom keeps its own look");
			}
		}

		//Its DynamicBone (Elasticity 0.1, Stiffness 0.3, Force -0.001) springs back straight: make it floppier while it moves.
		//Set by name (Traverse) right after Instantiate: the game's DynamicBone reads them in SetupParticles (called from its Start)
		private static void SoftenDynamicBone(GameObject condom)
		{
			foreach (MonoBehaviour behaviour in condom.GetComponents<MonoBehaviour>())
			{
				if (behaviour == null || behaviour.GetType().Name != "DynamicBone")
				{
					continue;
				}
				try
				{
					Traverse traverse = Traverse.Create(behaviour);
					traverse.Field("m_Stiffness").SetValue(0.08f);
					traverse.Field("m_Elasticity").SetValue(0.05f);
					traverse.Field("m_Force").SetValue(new Vector3(0f, -0.004f, 0f));
				}
				catch (Exception ex)
				{
					Plugin.Verbose("Remove Condom: couldn't soften the filled condom: " + ex.Message);
				}
			}
		}

		private static Material WornCondomMaterial()
		{
			try
			{
				if (Plugin.lstMale == null)
				{
					return null;
				}
				foreach (ChaControl item in Plugin.lstMale)
				{
					GameObject gameObject = item?.GetReferenceInfo(ChaReference.RefObjKey.S_GOMU);
					if (gameObject == null)
					{
						continue;
					}
					foreach (Renderer renderer in gameObject.GetComponentsInChildren<Renderer>(true))
					{
						if (renderer != null && renderer.sharedMaterial != null)
						{
							//Without the condom color this plugin put on it (the dropped condom gets that tint itself)
							return CondomColor.Untinted(renderer.sharedMaterial);
						}
					}
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Remove Condom: " + ex.Message);
			}
			return null;
		}

		private static bool PositionShootsOutside()
		{
			try
			{
				if (obiCtrl == null)
				{
					return true;
				}
				if (!(Traverse.Create(obiCtrl).Field("siruInfos").GetValue() is IDictionary dictionary))
				{
					return false;
				}
				int[] array = new int[2] { 0, 2 };
				foreach (int num in array)
				{
					if (!dictionary.Contains(num) || !(dictionary[num] is IDictionary dictionary2))
					{
						continue;
					}
					foreach (object value in dictionary2.Values)
					{
						if (value == null || !(Traverse.Create(value).Field("ShootInfo").GetValue() is IList list))
						{
							continue;
						}
						foreach (object item in list)
						{
							Traverse traverse = Traverse.Create(item);
							if (!traverse.Field("Inside").GetValue<bool>() && (traverse.Field("Anim").GetValue<string>() ?? "").Contains("M_OUT"))
							{
								return true;
							}
						}
					}
				}
				return false;
			}
			catch (Exception)
			{
				return true;
			}
		}

		internal static int KeptCount
		{
			get
			{
				kept.RemoveAll((KeptCondom k) => k == null);
				return kept.Count;
			}
		}

		private static float nextSurfaceCheck;

		internal static void Update()
		{
			if (Time.unscaledTime >= nextSurfaceCheck)
			{
				//The surface map also gives kept condoms the visible bed or floor to lie on
				nextSurfaceCheck = Time.unscaledTime + 1f;
				MapSurfaces.Ensure();
			}
			CondomColor.Update();
			WornFill.Update();
			SemenStains.Update();
			CheckPullOut();
			if (pendingEmitter != null && Time.time >= pendingTime)
			{
				ObiEmitterCtrl obiEmitterCtrl = pendingEmitter;
				pendingEmitter = null;
				if (obiEmitterCtrl != null && obiEmitterCtrl.isCondom && obiEmitterCtrl.shotCondom == null)
				{
					Plugin.Log.LogInfo($"Shoot Condom: the game didn't create its condom (emitter active {obiEmitterCtrl.isActiveAndEnabled}), the plugin shoots it");
					DropWornCondom(shoot: true, obiEmitterCtrl);
				}
			}
			if (shootPending && Time.time >= shootTime)
			{
				shootPending = false;
				string text = Plugin.flags?.nowAnimStateName ?? "";
				if (Plugin.flags.isCondom && text.Contains("M_OUT"))
				{
					DropWornCondom(shoot: true);
				}
			}
			if (Plugin.ClearEverythingKey != null && Plugin.ClearEverythingKey.Value.IsDown())
			{
				ClearKept();
				SemenStains.Clear();
			}
			else if (Plugin.ClearCondomsKey != null && Input.GetKeyDown(Plugin.ClearCondomsKey.Value.MainKey) && Plugin.ClearCondomsKey.Value.Modifiers.All((KeyCode x) => Input.GetKey(x)))
			{
				ClearKept();
			}
			else if (kept.Count > 0)
			{
				TrimToMax();
			}
		}

		[HarmonyPrefix]
		[HarmonyPatch(typeof(ObiCtrl), "Proc")]
		public static void ObiProcPre(ObiCtrl __instance)
		{
			obiCtrl = __instance;
		}

		/// <summary>
		/// Remove the kept condoms (Clear Kept Condoms shortcut)
		/// </summary>
		internal static void ClearKept()
		{
			int count = 0;
			foreach (KeptCondom item in kept)
			{
				if (item != null)
				{
					UnityEngine.Object.Destroy(item.gameObject);
					count++;
				}
			}
			kept.Clear();
			Plugin.Log.LogInfo($"Keep Used Condoms: removed {count} kept condoms");
		}

		internal static void ClearAll()
		{
			CondomColor.ClearAll();
			WornFill.ClearAll();
			SemenStains.ClearAll();
			obiCtrl = null;
			lastAnim = null;
			pullingWithCondom = false;
			shootPending = false;
			pendingEmitter = null;
			BodyShape.ClearCache();
			droppedOff.Clear();
			foreach (KeptCondom item in kept)
			{
				if (item != null)
				{
					UnityEngine.Object.Destroy(item.gameObject);
				}
			}
			kept.Clear();
		}
	}

	/// <summary>
	/// A thrown condom passes through the characters for a moment (it starts right by them), then collides with them again
	/// </summary>
	internal class ThrowGrace : MonoBehaviour
	{
		private readonly List<KeyValuePair<Collider, Collider>> ignored = new List<KeyValuePair<Collider, Collider>>();

		private float until;

		internal static void Begin(GameObject condom, float seconds)
		{
			ThrowGrace grace = condom.AddComponent<ThrowGrace>();
			grace.until = Time.time + seconds;
			Collider[] own = condom.GetComponentsInChildren<Collider>(true);
			foreach (List<ChaControl> list in new List<ChaControl>[2] { Plugin.lstFemale, Plugin.lstMale })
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
					foreach (Collider other in chara.GetComponentsInChildren<Collider>(true))
					{
						foreach (Collider mine in own)
						{
							if (mine != null && other != null && !other.isTrigger)
							{
								Physics.IgnoreCollision(mine, other, true);
								grace.ignored.Add(new KeyValuePair<Collider, Collider>(mine, other));
							}
						}
					}
				}
			}
		}

		private void Update()
		{
			if (Time.time < until)
			{
				return;
			}
			foreach (KeyValuePair<Collider, Collider> pair in ignored)
			{
				if (pair.Key != null && pair.Value != null)
				{
					Physics.IgnoreCollision(pair.Key, pair.Value, false);
				}
			}
			ignored.Clear();
			Destroy(this);
		}
	}
}
