using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KKS_CondomEnhancer
{
	/// <summary>
	/// Condom Enhancer: used condoms stay in the H scene, condoms come off when pulling out
	/// after cumming inside (filled model), positions without a condom shot of their own (e.g. ksPlug's pose selector) still shoot one,
	/// condom colors (one color worn and dropped, optionally random each time one is put on),
	/// and semen stains where the semen lands on the map.
	///
	/// One DLL for both the desktop game (HSceneProc) and official VR (VRHScene): every game type used here exists in both
	/// Assembly-CSharp builds, and the H scene class is looked up by name at runtime.
	/// </summary>
	[BepInPlugin(GUID, DisplayName, Version)]
	[BepInProcess("KoikatsuSunshine")]
	[BepInProcess("KoikatsuSunshine_VR")]
	public class Plugin : BaseUnityPlugin
	{
		public const string GUID = "kks.condomenhancer";
		public const string PluginName = "KKS_CondomEnhancer";
		public const string DisplayName = "Condom Enhancer";
		public const string Version = "1.7.2";

		//The plugin's GUID before it was renamed: its settings are taken over once
		private const string OldGUID = "kks.condomkeeper";

		internal static ManualLogSource Log;

		internal static ConfigEntry<bool> KeepUsedCondoms;
		internal static ConfigEntry<int> MaxKeptCondoms;
		internal static ConfigEntry<FilledCondomRemoval> FilledCondomRemovalSetting;
		internal static ConfigEntry<bool> SemenInWornCondom;
		internal static ConfigEntry<bool> ThrowFilledCondom;
		internal static ConfigEntry<float> ThrowDistance;
		internal static ConfigEntry<float> FillSize;
		internal static ConfigEntry<bool> ShootMissingCondom;
		internal static ConfigEntry<bool> FilledCondomAfterInside;
		internal static ConfigEntry<KeyboardShortcut> ClearCondomsKey;
		internal static ConfigEntry<Color> CondomColorSetting;
		internal static ConfigEntry<bool> RandomColor;
		internal static ConfigEntry<float> RandomSaturation;
		internal static ConfigEntry<Color> SemenColor;
		internal static ConfigEntry<float> SemenBrightness;
		internal static ConfigEntry<bool> SemenStainsEnabled;
		internal static ConfigEntry<int> MaxStains;
		internal static ConfigEntry<float> StainSize;
		internal static ConfigEntry<float> StainBrightness;
		internal static ConfigEntry<StainLook> StainLookSetting;
		internal static ConfigEntry<bool> FemaleFluidStains;
		internal static ConfigEntry<KeyboardShortcut> ClearStainsKey;
		internal static ConfigEntry<KeyboardShortcut> ClearEverythingKey;

		internal static ConfigEntry<bool> VerboseLog;

		/// <summary>
		/// The H scene: HSceneProc (desktop) or VRHScene (official VR)
		/// </summary>
		internal static Type SceneType;
		private static MonoBehaviour scene;
		private static float nextSceneSearch;

		internal static HFlag flags;
		internal static List<ChaControl> lstFemale;
		internal static List<ChaControl> lstMale;

		private void Awake()
		{
			Log = Logger;
			//Before the first Bind writes it: a new config file means the old plugin's settings can be taken over
			bool newConfig = !System.IO.File.Exists(Config.ConfigFilePath);

			KeepUsedCondoms = Config.Bind("1. Condoms", "Keep Used Condoms", true,
				"Used condoms (after cumming outside with a condom on) stay in the scene instead of disappearing at the next action. " +
				"They keep their physics while on someone's body, and stay where they land once they fall off. " +
				"Changing position or location doesn't remove them; they are removed at the end of H, or with the Clear Kept Condoms shortcut.");
			MaxKeptCondoms = Config.Bind("1. Condoms", "Max Kept Condoms", 30,
				new ConfigDescription("How many used condoms are kept at most. When there are more, the oldest one is removed.",
					new AcceptableValueRange<int>(1, 30)));
			FilledCondomRemovalSetting = Config.Bind("1. Condoms", "Filled Condom Comes Off", FilledCondomRemoval.WhenCondomTurnedOff,
				"When the condom comes off after cumming inside with it. " +
				"When Condom Turned Off: it stays on after pulling out; turning the condom off (the game's condom / raw insert button) drops it from the tip. " +
				"When Pulling Out: it drops from the tip when the pull-out animation ends, and the condom is turned off. " +
				"Never: the plugin doesn't drop it (turning the condom off just hides it, like the game). " +
				"With Keep Used Condoms enabled, a dropped condom stays in the scene like the others.");
			ThrowFilledCondom = Config.Bind("1. Condoms", "Throw Filled Condom When Turned Off", true,
				"When you turn the condom off after cumming inside (Filled Condom Comes Off = When Condom Turned Off), the filled condom is thrown " +
				"the way you are looking (the game camera, or the headset in VR), instead of just dropping.");
			ThrowDistance = Config.Bind("1. Condoms", "Throw Distance", 0.8f,
				new ConfigDescription("How far the filled condom is thrown (m). Shorter where something taller is in the way.", new AcceptableValueRange<float>(0.2f, 2f)));
			SemenInWornCondom = Config.Bind("1. Condoms", "Semen in Worn Condom", true,
				"After cumming inside with a condom on, the tip of the worn condom fills with semen, a bit more each time, until the condom comes off.");
			FillSize = Config.Bind("1. Condoms", "Semen in Worn Condom Size", 1f,
				new ConfigDescription("Size of the semen in the worn condom (multiplier).", new AcceptableValueRange<float>(0.3f, 3f)));
			FilledCondomAfterInside = Config.Bind("1. Condoms", "Filled Condom Model After Cumming Inside", true,
				"The condom that comes off after cumming inside (Filled Condom Comes Off) uses the game's unused " +
				"filled model (p_gomu_tobi_a): see-through, with the semen inside as its own part, and soft (it bends). " +
				"Off: the same model as the condoms shot when cumming outside.");
			ShootMissingCondom = Config.Bind("1. Condoms", "Shoot Condom in Positions Without One", true,
				"Some positions (e.g. added by ksPlug's pose selector) have no condom shot of their own, so cumming outside with a condom on shoots nothing. " +
				"In those positions, shoot the condom like the game does, during the outside finish. Positions with their own condom shot are not affected.");
			CondomColorSetting = Config.Bind("2. Colors", "Condom Color", Color.white,
				"Tints the condom worn on the penis and the condoms that come off or are shot, the same color (a condom keeps its color when it drops). " +
				"It multiplies the game's own condom colors: white = the game's look. The alpha (A) scales the glass shine. " +
				"Condoms already lying around keep the color they had.");
			RandomColor = Config.Bind("2. Colors", "Random Color Each Time", true,
				"Every time a condom is put on, it gets a new random color (the alpha of Condom Color is still used; Condom Color itself is then ignored). Condoms already lying around keep theirs.");
			RandomSaturation = Config.Bind("2. Colors", "Random Color Strength", 1f,
				new ConfigDescription("How strong the random colors are: 0 = white, 1 = full color.", new AcceptableValueRange<float>(0f, 1f)));
			SemenColor = Config.Bind("2. Colors", "Semen Color", Color.white,
				"Tints the semen inside the filled condom (Filled Condom Model After Cumming Inside; applies to condoms that come off from now on) and the semen stains (all of them).");
			SemenBrightness = Config.Bind("2. Colors", "Semen Brightness", 2f,
				new ConfigDescription("Brightens the semen inside the filled condom (multiplies Semen Color), so it shows through the condom.", new AcceptableValueRange<float>(0.5f, 3f)));
			SemenStainsEnabled = Config.Bind("3. Semen Stains", "Semen Stains", true,
				"Where the semen touches the map (floor, bed, walls, furniture), a stain stays. " +
				"Changing position or location doesn't remove them; they are removed at the end of H, or with the Clear Semen Stains shortcut. " +
				"Characters are not stained by this (the game does that itself).");
			MaxStains = Config.Bind("3. Semen Stains", "Max Stains", 60,
				new ConfigDescription("How many stains are kept at most. When there are more, the oldest one is removed.", new AcceptableValueRange<int>(1, 200)));
			StainSize = Config.Bind("3. Semen Stains", "Stain Size", 1f,
				new ConfigDescription("Size of the stains (multiplier).", new AcceptableValueRange<float>(0.3f, 3f)));
			StainBrightness = Config.Bind("3. Semen Stains", "Stain Brightness", 1f,
				new ConfigDescription("Brightness of the stains (multiplies Semen Color).", new AcceptableValueRange<float>(0.3f, 3f)));
			StainLookSetting = Config.Bind("3. Semen Stains", "Stain Look", StainLook.Matte,
				"Matte: plain white stains without shine. Glossy: the see-through, shiny look of the semen in the filled condom (reflects light, can look pinkish).");
			FemaleFluidStains = Config.Bind("3. Semen Stains", "Female Fluids Stain Too", false,
				"Also leave stains where the female characters' fluids land. Applies from the next fluid shot.");
			ClearEverythingKey = Config.Bind("4. Shortcuts", "Clear All", KeyboardShortcut.Empty,
				"Press this key to remove all kept condoms and all semen stains at once.");
			ClearStainsKey = Config.Bind("4. Shortcuts", "Clear Semen Stains", KeyboardShortcut.Empty,
				"Press this key to remove all the semen stains.");
			ClearCondomsKey = Config.Bind("4. Shortcuts", "Clear Kept Condoms", KeyboardShortcut.Empty,
				"Press this key to remove all the used condoms kept by Keep Used Condoms.");
			VerboseLog = Config.Bind("5. Debug", "Verbose Log", false,
				"Write every step (condom shot, kept, stuck to a bone, landed...) to the BepInEx log.");

			if (newConfig)
				TakeOverOldSettings();
			else
			{
				//1.4.0 inserted "3. Semen Stains": the shortcut and debug sections moved down one
				TakeOverMoved("3. Shortcuts", ClearCondomsKey);
				TakeOverMoved("4. Debug", VerboseLog);
				TakeOverOldRemoval();
			}
			SemenColor.SettingChanged += (s, e) => { SemenStains.ApplyColor(); FillBulb.ApplyColor(); };
			SemenBrightness.SettingChanged += (s, e) => FillBulb.ApplyColor();
			StainBrightness.SettingChanged += (s, e) => SemenStains.ApplyColor();
			StainLookSetting.SettingChanged += (s, e) => SemenStains.ChangeLook();
			CondomColorSetting.SettingChanged += (s, e) => CondomColor.SettingsChanged();
			RandomColor.SettingChanged += (s, e) => CondomColor.SettingsChanged();

			SceneType = AccessTools.TypeByName("VRHScene") ?? AccessTools.TypeByName("HSceneProc");
			if (SceneType == null)
			{
				Log.LogError("Neither HSceneProc nor VRHScene was found, the plugin does nothing");
				return;
			}

			var harmony = new Harmony(GUID);
			SafePatchAll(harmony, typeof(CondomKeeper));
			PatchScene(harmony, "ChangeAnimator", nameof(CondomKeeper.ChangeAnimatorPre), nameof(CondomKeeper.PositionChangeFinalizer));
			PatchScene(harmony, "GotoPointMoveScene", nameof(CondomKeeper.GotoPointMoveScenePre), nameof(CondomKeeper.PositionChangeFinalizer));

			Log.LogInfo($"{PluginName} {Version} loaded ({SceneType.Name})");
			WarnIfHSceneOptionsAlsoOn();
		}

		/// <summary>
		/// The H scene class differs between the desktop game and VR, so its patches are applied by name
		/// </summary>
		private static void PatchScene(Harmony harmony, string method, string prefix, string finalizer)
		{
			try
			{
				var original = AccessTools.Method(SceneType, method) ?? throw new MissingMethodException(SceneType.Name + "." + method + " not found");
				harmony.Patch(original,
					prefix: new HarmonyMethod(typeof(CondomKeeper), prefix),
					finalizer: new HarmonyMethod(typeof(CondomKeeper), finalizer));
			}
			catch (Exception ex)
			{
				Log.LogWarning($"Failed to patch {SceneType.Name}.{method}: position changes may not release condoms from bodies ({ex.GetType().Name}: {ex.Message})");
			}
		}

		/// <summary>
		/// Each [HarmonyPatch] method is applied on its own, so one game method that differs only disables that part
		/// </summary>
		private static void SafePatchAll(Harmony harmony, Type patchClass)
		{
			foreach (MethodInfo method in AccessTools.GetDeclaredMethods(patchClass))
			{
				var attrs = method.GetCustomAttributes(typeof(HarmonyPatch), false);
				if (attrs.Length == 0)
					continue;
				var hm = new HarmonyMethod(method);
				bool pre = method.IsDefined(typeof(HarmonyPrefix), false);
				bool post = method.IsDefined(typeof(HarmonyPostfix), false);
				bool fin = method.IsDefined(typeof(HarmonyFinalizer), false);
				foreach (HarmonyPatch attr in attrs)
				{
					var info = attr.info;
					string name = (info.declaringType?.Name ?? "?") + "." + info.methodName;
					try
					{
						var original = AccessTools.Method(info.declaringType, info.methodName, info.argumentTypes) ?? throw new MissingMethodException(name + " not found");
						harmony.Patch(original, prefix: pre ? hm : null, postfix: post ? hm : null, finalizer: fin ? hm : null);
					}
					catch (Exception ex)
					{
						Log.LogWarning($"Failed to apply patch {method.Name} to {name}. The related feature may not work in this game version. ({ex.GetType().Name}: {ex.Message})");
					}
				}
			}
		}

		/// <summary>
		/// KKS_HSceneOptions had the same features: if they are still on there, both plugins would handle the same condoms
		/// </summary>
		private void WarnIfHSceneOptionsAlsoOn()
		{
			try
			{
				string file = System.IO.Path.Combine(Paths.ConfigPath, SceneType.Name == "VRHScene" ? "MK.KKS_HSceneOptions_VR.cfg" : "MK.KKS_HSceneOptions.cfg");
				if (!System.IO.File.Exists(file))
					return;
				var on = new List<string>();
				foreach (string line in System.IO.File.ReadAllLines(file))
				{
					string l = line.Trim();
					foreach (string key in new[] { "Keep Used Condoms", "Remove Condom When Pulling Out After Cumming Inside", "Shoot Condom in Positions Without One" })
						if (l.StartsWith(key + " =", StringComparison.Ordinal) && l.EndsWith("true", StringComparison.OrdinalIgnoreCase))
							on.Add(key);
				}
				if (on.Count > 0)
					Log.LogWarning("KKS_HSceneOptions still has these condom settings on: " + string.Join(", ", on.ToArray()) +
						". Turn them off there (F1 → KKS_HSceneOptions → Finish & Orgasm), this plugin replaces them.");
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// The plugin was KKS_CondomKeeper (kks.condomkeeper.cfg). On the first start under the new name, copy its values over:
		/// same setting names; Clear Kept Condoms moved from "2. Shortcuts" and Verbose Log from "3. Debug", so keys are matched by name only.
		/// </summary>
		private void TakeOverOldSettings()
		{
			try
			{
				string old = System.IO.Path.Combine(Paths.ConfigPath, OldGUID + ".cfg");
				if (!System.IO.File.Exists(old))
					return;
				var values = new Dictionary<string, string>();
				foreach (string line in System.IO.File.ReadAllLines(old))
				{
					string l = line.Trim();
					if (l.Length == 0 || l.StartsWith("#") || l.StartsWith("["))
						continue;
					int eq = l.IndexOf('=');
					if (eq > 0)
						values[l.Substring(0, eq).Trim()] = l.Substring(eq + 1).Trim();
				}
				int count = 0;
				foreach (ConfigDefinition def in new List<ConfigDefinition>(Config.Keys))
				{
					if (values.TryGetValue(def.Key, out string value))
					{
						Config[def].SetSerializedValue(value);
						count++;
					}
				}
				Config.Save();
				Log.LogInfo($"Took over {count} settings from the old plugin's config ({OldGUID}.cfg); it is no longer used and can be deleted");
			}
			catch (Exception ex)
			{
				Log.LogWarning("Couldn't take over the old settings: " + ex.Message);
			}
		}

		/// <summary>
		/// A setting whose section was renamed: its value is still in the file under the old section (an orphaned entry)
		/// </summary>
		private void TakeOverMoved(string oldSection, ConfigEntryBase entry)
		{
			try
			{
				var orphans = Traverse.Create(Config).Property("OrphanedEntries").GetValue() as Dictionary<ConfigDefinition, string>;
				var old = new ConfigDefinition(oldSection, entry.Definition.Key);
				if (orphans != null && orphans.TryGetValue(old, out string value))
				{
					entry.SetSerializedValue(value);
					orphans.Remove(old);
					Config.Save();
					Log.LogInfo($"Moved setting {entry.Definition.Key} from [{oldSection}] to [{entry.Definition.Section}]");
				}
			}
			catch (Exception ex)
			{
				Log.LogWarning("Couldn't move the setting " + entry.Definition.Key + ": " + ex.Message);
			}
		}

		/// <summary>
		/// 1.5.0 replaced Remove Condom When Pulling Out After Cumming Inside (on/off) with Filled Condom Comes Off:
		/// off becomes Never; on takes the new default (When Condom Turned Off)
		/// </summary>
		private void TakeOverOldRemoval()
		{
			try
			{
				var orphans = Traverse.Create(Config).Property("OrphanedEntries").GetValue() as Dictionary<ConfigDefinition, string>;
				var old = new ConfigDefinition("1. Condoms", "Remove Condom When Pulling Out After Cumming Inside");
				if (orphans != null && orphans.TryGetValue(old, out string value))
				{
					if (value.Trim().Equals("false", StringComparison.OrdinalIgnoreCase))
					{
						FilledCondomRemovalSetting.Value = FilledCondomRemoval.Never;
					}
					orphans.Remove(old);
					Config.Save();
					Log.LogInfo($"Replaced Remove Condom When Pulling Out After Cumming Inside ({value}) with Filled Condom Comes Off ({FilledCondomRemovalSetting.Value})");
				}
			}
			catch (Exception ex)
			{
				Log.LogWarning("Couldn't take over Remove Condom When Pulling Out After Cumming Inside: " + ex.Message);
			}
		}

		internal static void Verbose(string message)
		{
			if (VerboseLog != null && VerboseLog.Value)
				Log.LogInfo(message);
		}

		/// <summary>
		/// Called by the H scene patches (ChangeAnimator, GotoPointMoveScene), which run at the start of H too
		/// </summary>
		internal static void SetScene(object instance)
		{
			//Always re-read: the scene object exists before its characters are created (HSceneProc.CreateCharacter
			//sets male later), so an early attach can leave lstMale empty
			if (instance is MonoBehaviour mb && mb != null)
				Attach(mb);
		}

		internal static void RefreshCharacters()
		{
			if (scene != null && CharactersMissing())
				Attach(scene);
		}

		private static bool CharactersMissing() =>
			lstMale == null || lstMale.Count == 0 || lstFemale == null || lstFemale.Count == 0;

		private static void Attach(MonoBehaviour instance)
		{
			scene = instance;
			var trav = Traverse.Create(instance);
			flags = trav.Field("flags").GetValue() as HFlag;
			lstFemale = trav.Field("lstFemale").GetValue() as List<ChaControl>;
			lstMale = new List<ChaControl>();
			foreach (string field in new[] { "male", "male1" })
			{
				var male = trav.Field(field).GetValue() as ChaControl;
				if (male != null)
					lstMale.Add(male);
			}
			Verbose($"H scene found ({instance.GetType().Name}), {lstFemale?.Count ?? 0} female, {lstMale.Count} male");
		}

		private void Update()
		{
			if (SceneType == null)
				return;

			if (scene == null)
			{
				//The H scene ended (the object is gone): remove everything kept
				if (!ReferenceEquals(scene, null))
				{
					scene = null;
					flags = null;
					lstFemale = null;
					lstMale = null;
					CondomKeeper.ClearAll();
					Verbose("H scene ended, kept condoms removed");
				}
				if (Time.unscaledTime < nextSceneSearch)
					return;
				nextSceneSearch = Time.unscaledTime + 1f;
				var found = FindObjectOfType(SceneType) as MonoBehaviour;
				if (found == null)
					return;
				Attach(found);
			}
			else if (flags == null || (CharactersMissing() && Time.unscaledTime >= nextSceneSearch))
			{
				//Attached before the characters were loaded: read them again (once a second)
				nextSceneSearch = Time.unscaledTime + 1f;
				Attach(scene);
			}

			if (flags != null)
				CondomKeeper.Update();
		}
	}
}
