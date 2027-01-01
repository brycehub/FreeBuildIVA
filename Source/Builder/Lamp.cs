using System;
using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// A lamp that was put in a cabin shines in there. What it does, like the colour and whether it's on, is up to a real part
	// with the game's own light module, out of sight like other equipment. For a ship's light that's the light itself. The
	// lamps from the cabins of other mods are only for show, so those get a small part that's nothing but a switch.
	public class Lamp : MonoBehaviour
	{
		public const string SwitchPart = "fbiLamp";
		const int Cabin = 1 << 16 | 1 << 20;
		const float Furthest = 12; // metres. A spotlight reaches further, but not in here.

		class Beam
		{
			public Light Light, Outside; // the second one is for what belongs to the ship itself, under a dome
			public float Strength;
			public int Number; // which of the part's own lights it goes by
		}

		class Glow
		{
			public Renderer Renderer;
			public Color Usual;
		}

		static readonly int glowColour = Shader.PropertyToID("_EmissiveColor");
		static readonly Dictionary<string, bool> known = new Dictionary<string, bool>();
		static MaterialPropertyBlock paint;

		readonly List<Beam> beams = new List<Beam>();
		readonly List<Glow> glows = new List<Glow>();
		Item item;
		Part real;
		Light[] theirs;
		float[] usual;
		float lookAgain;
		Color shown = Color.clear, tint = Color.white; // (what colour a lamp has by itself, like the red one from an airlock)
		ModuleLight module;

		public static bool IsSwitch(Device device) { return device != null && device.PartName == SwitchPart; }

		public static AvailablePart PartOf(string source)
		{
			return Device.Is(source) ? PartLoader.getPartInfoByName(source.Substring(Device.Prefix.Length)) : source != null && source.StartsWith("part:", StringComparison.Ordinal) ? PartLoader.getPartInfoByName(source.Substring(5)) : null;
		}

		public static bool IsLamp(string source)
		{
			if (string.IsNullOrEmpty(source)) return false;
			bool isOne;
			if (known.TryGetValue(source, out isOne)) return isOne;
			if (source.StartsWith("prop:", StringComparison.Ordinal)) isOne = Catalog.IsLight(source.Substring(5));
			else
			{
				AvailablePart info = PartOf(source);
				isOne = info != null && info.partPrefab != null && info.partPrefab.FindModuleImplementing<ModuleLight>() != null && info.partPrefab.GetComponentInChildren<Light>(true) != null;
				if (isOne) foreach (PartModule module in info.partPrefab.Modules) if (module.moduleName.IndexOf("Wheel", StringComparison.Ordinal) >= 0) isOne = false; // landing gear
			}
			return known[source] = isOne;
		}

		// The switch needs a light for the game's module to work with. It has to be there before anything is copied from it.
		public static void Prepare()
		{
			known.Clear();
			AvailablePart info = PartLoader.getPartInfoByName(SwitchPart);
			Transform model = info == null || info.partPrefab == null ? null : info.partPrefab.transform.Find("model");
			if (model == null || model.Find("lamp") != null) return;
			Light light = new GameObject("lamp").AddComponent<Light>();
			light.transform.SetParent(model, false);
			light.type = LightType.Point;
			light.cullingMask = 0;
			light.range = Tiny;
			light.intensity = 1;
		}

		// The part itself doesn't shine: it's in the same spot, but outside
		const float Tiny = 0.001f;
		public static void Dim(Light light)
		{
			if (light.cullingMask != 0) light.cullingMask = 0;
			if (light.range > Tiny) light.range = Tiny;
		}

		// The game only shows the colours in the hangar
		public static void ShowColours(Part part)
		{
			foreach (PartModule module in part.Modules)
			{
				ModuleLight light = module as ModuleLight;
				if (light == null || light.disableColorPicker) continue;
				foreach (string name in new[] { "lightR", "lightG", "lightB", "colorChanger" }) if (light.Fields[name] != null) light.Fields[name].guiActive = light.Fields[name].guiActiveEditor = true;
			}
		}

		public static void SwitchOn(Part part)
		{
			foreach (PartModule module in part.Modules)
			{
				ModuleLight light = module as ModuleLight;
				if (light != null) light.isOn = true;
			}
		}

		public static void Put(Item item)
		{
			if (item == null || item.Body == null || !IsLamp(item.Source)) return;
			Lamp lamp = item.Body.gameObject.AddComponent<Lamp>();
			lamp.item = item;
			try { lamp.Make(); }
			catch (Exception error) { Debug.LogError("[FreeBuildIVA] " + item.Source + " doesn't shine: " + error); }
		}

		void Make()
		{
			AvailablePart info = PartOf(item.Source);
			if (info != null)
			{
				Light[] own = info.partPrefab.GetComponentsInChildren<Light>(true);
				Transform top = info.partPrefab.transform;
				for (int i = 0; i < own.Length; ++i)
				{
					Light from = own[i];
					Light light = Add(from.type == LightType.Spot ? LightType.Spot : LightType.Point, top.InverseTransformPoint(from.transform.position), Quaternion.Inverse(top.rotation) * from.transform.rotation, Mathf.Clamp(from.range, 4, Furthest), from.intensity > 0.05f ? from.intensity : 1, i);
					light.spotAngle = from.spotAngle;
					// what a beam falls on lights up the rest of a cabin a little
					if (light.type == LightType.Spot) Add(LightType.Point, light.transform.localPosition + light.transform.localRotation * Vector3.forward * 0.12f, Quaternion.identity, 2.5f, 0.45f, i);
				}
			}
			else
			{
				// a few lamps have a light in them that never got to shine on a cabin
				foreach (Light old in GetComponentsInChildren<Light>(true)) old.enabled = false;
				Add(LightType.Point, item.Bounds.center, Quaternion.identity, 3, 0.9f, 0);
				isAimed = false;
				isLoose = true;
			}
			foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
			{
				Material material = renderer.sharedMaterial;
				if (material == null || !material.HasProperty(glowColour)) continue;
				Color colour = material.GetColor(glowColour);
				glows.Add(new Glow { Renderer = renderer, Usual = colour.maxColorComponent < 0.05f ? Color.white : colour });
				if (isLoose && colour.maxColorComponent >= 0.05f) tint = colour / colour.maxColorComponent;
			}
			LateUpdate();
		}

		bool isAimed = true, isLoose; // whether it's a lamp without a light of its own
		Vector3 wasAt;
		Quaternion wasTurned;

		Light Add(LightType type, Vector3 at, Quaternion turn, float range, float strength, int number)
		{
			GameObject holder = new GameObject("InteriorBuilder light") { layer = gameObject.layer };
			holder.transform.SetParent(transform, false);
			holder.transform.localPosition = at;
			holder.transform.localRotation = turn;
			Light light = holder.AddComponent<Light>();
			light.type = type;
			light.range = range;
			light.intensity = strength;
			light.shadows = LightShadows.None;
			bool isUnderDome = Domes.IsDome(item.Room.Model);
			light.cullingMask = isUnderDome && !item.Room.IsLive ? Cabin | 1 << Domes.OutsideLayer : Cabin;
			beams.Add(new Beam { Light = light, Strength = strength, Number = number });
			return light;
		}

		// Only the middle of the cabin is certain to be on the right side of the wall it hangs on
		void Aim()
		{
			isAimed = true;
			wasAt = transform.localPosition;
			wasTurned = transform.localRotation;
			Vector3 middle = item.Center, inwards = item.Room.Root.TransformPoint(item.Room.Bounds.center) - middle;
			foreach (Beam beam in beams) beam.Light.transform.position = middle + inwards.normalized * Mathf.Min(0.14f, inwards.magnitude);
		}

		void Find()
		{
			if (real != null || item.Device == null || Time.unscaledTime < lookAgain) return;
			lookAgain = Time.unscaledTime + 0.3f;
			real = item.Device.Real != null ? item.Device.Real : Devices.Find(item.Room.Part, item.Device.Id);
			if (real == null) return;
			module = real.FindModuleImplementing<ModuleLight>();
			List<Light> found = new List<Light>();
			foreach (Light light in real.GetComponentsInChildren<Light>(true)) if (light.GetComponentInParent<Part>() == real) found.Add(light);
			theirs = found.ToArray();
			AvailablePart info = real.partInfo;
			Light[] first = info == null ? new Light[0] : info.partPrefab.GetComponentsInChildren<Light>(true);
			usual = new float[theirs.Length];
			for (int i = 0; i < usual.Length; ++i) usual[i] = i < first.Length && first[i].intensity > 0.05f ? first[i].intensity : 1;
		}

		void LateUpdate()
		{
			if (item == null || item.Room == null || item.Room.Model == null) return;
			Find();
			if (!isAimed || isLoose && (transform.localPosition != wasAt || transform.localRotation != wasTurned)) Aim();
			bool isBuilt = item.Device == null || item.Device.IsBuilt || IsSwitch(item.Device);
			Color most = Color.black;
			foreach (Beam beam in beams)
			{
				Color colour = Color.white;
				float share = isBuilt ? 1 : 0;
				if (real != null && theirs.Length > 0)
				{
					Light their = theirs[Mathf.Min(beam.Number, theirs.Length - 1)];
					if (their != null)
					{
						colour = module == null || module.disableColorPicker ? their.color : new Color(module.lightR, module.lightG, module.lightB);
						share = their.enabled && their.gameObject.activeInHierarchy ? Mathf.Clamp01(their.intensity / usual[Mathf.Min(beam.Number, usual.Length - 1)]) : 0;
					}
				}
				bool isOn = share > 0.01f;
				if (beam.Light.enabled != isOn) beam.Light.enabled = isOn;
				beam.Light.color = colour * tint;
				beam.Light.intensity = beam.Strength * share;
				if (share > 0) most = Color.Lerp(Color.black, colour, share);
				ShineOutside(beam, isOn);
			}
			Paint(most);
		}

		// The floor and the walls under a dome are the part's own, and the game draws those in another place than the cabins
		void ShineOutside(Beam beam, bool isOn)
		{
			if (!item.Room.IsLive || !Domes.IsDome(item.Room.Model)) return;
			isOn &= DeviceMenu.IsInside;
			if (beam.Outside == null)
			{
				if (!isOn) return;
				beam.Outside = new GameObject("InteriorBuilder light on the ship").AddComponent<Light>();
				beam.Outside.type = beam.Light.type;
				beam.Outside.range = beam.Light.range;
				beam.Outside.spotAngle = beam.Light.spotAngle;
				beam.Outside.shadows = LightShadows.None;
				beam.Outside.cullingMask = 1 << Domes.OutsideLayer;
			}
			if (beam.Outside.enabled != isOn) beam.Outside.enabled = isOn;
			if (!isOn) return;
			beam.Outside.color = beam.Light.color;
			beam.Outside.intensity = beam.Light.intensity;
			beam.Outside.transform.position = InternalSpace.InternalToWorld(beam.Light.transform.position);
			beam.Outside.transform.rotation = InternalSpace.InternalToWorld(beam.Light.transform.rotation);
		}

		void Paint(Color colour)
		{
			colour.a = 1;
			if (colour == shown) return;
			shown = colour;
			if (paint == null) paint = new MaterialPropertyBlock();
			foreach (Glow glow in glows)
			{
				if (glow.Renderer == null) continue;
				glow.Renderer.GetPropertyBlock(paint);
				paint.SetColor(glowColour, glow.Usual * colour);
				glow.Renderer.SetPropertyBlock(paint);
			}
		}

		void OnDisable() { foreach (Beam beam in beams) if (beam.Outside != null) beam.Outside.enabled = false; }
		void OnDestroy() { foreach (Beam beam in beams) if (beam.Outside != null) Destroy(beam.Outside.gameObject); }

		// ---- the key ----

		// FreeIva keeps the ship's keys from working while you walk around. The one for the lights is handy in there. It goes by
		// what you see: if anything's on, everything goes off.
		public static void CheckKey()
		{
			if (!GameSettings.HEADLIGHT_TOGGLE.GetKeyDown(true) || Typing.IsOn || !InputLockManager.IsLocked(ControlTypes.GROUP_LIGHTS)) return;
			Toggle(FlightGlobals.ActiveVessel);
		}

		public static void Toggle(Vessel vessel)
		{
			if (vessel == null) return;
			bool isAnyOn = false;
			foreach (Part part in vessel.parts)
			{
				if (!ModuleCabinDevice.IsHidden(part)) continue;
				foreach (PartModule module in part.Modules)
				{
					ModuleLight light = module as ModuleLight;
					if (light != null) isAnyOn |= light.isOn;
				}
			}
			// The game does nothing if the ship thinks its lights are that way already. A lamp built in flight is on without it knowing.
			vessel.ActionGroups.groups[BaseAction.GetGroupIndex(KSPActionGroup.Light)] = isAnyOn;
			vessel.ActionGroups.SetGroup(KSPActionGroup.Light, !isAnyOn);
		}
	}
}
