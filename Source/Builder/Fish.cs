using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace FreeBuildIVA.Builder
{
	// Fish for a tank. They're Station Parts' own, from its aquaculture cabin, but there they swim one fixed round through a tank
	// of three metres. These find their own way through a small one. Equipment.cfg says which fish, how big and where the water is.
	public class Fish : MonoBehaviour
	{
		class Swimmer
		{
			public Transform Self, Body, Tail;
			public Quaternion BodyRest, TailRest;
			public Vector3 BodyUp, TailUp; // the way it wags, in the bone's own space
			public SkinnedMeshRenderer Looks;
			public Vector3 Speed, Start, Room; // its round: how fast and from where it goes back and forth, and how far it can
			public float Wag, Pace;
			public Quaternion Heading = Quaternion.identity;
		}

		readonly List<Swimmer> swimmers = new List<Swimmer>();
		Bounds water;
		float clock;

		public static void Put(GameObject body, AvailablePart info)
		{
			ModuleCabinDevice module = info == null ? null : ModuleCabinDevice.On(info.partPrefab);
			if (module == null || string.IsNullOrEmpty(module.fish)) return;
			InternalModel home = PartLoader.GetInternalPart(module.fishFrom);
			if (home == null) return;
			Fish fish = body.AddComponent<Fish>();
			fish.water = new Bounds(module.waterCenter, module.waterSize);
			fish.Pour();
			Random dice = new Random(7);
			foreach (string one in module.fish.Split(','))
			{
				try { fish.Add(home, one.Trim(), dice); }
				catch (Exception error) { Debug.LogWarning("[FreeBuildIVA] no " + one.Trim() + ": " + error.Message); }
			}
		}

		static Material wet;

		void Pour()
		{
			if (wet == null)
			{
				Texture2D blue = new Texture2D(1, 1) { name = "FreeBuildIVA water" };
				blue.SetPixel(0, 0, new Color(0.25f, 0.65f, 0.72f, 0.45f));
				blue.Apply();
				wet = new Material(Shader.Find("KSP/Alpha/Translucent")) { name = "FreeBuildIVA water", mainTexture = blue };
				wet.renderQueue -= 1; // it's behind the glass
			}
			GameObject self = GameObject.CreatePrimitive(PrimitiveType.Cube);
			DestroyImmediate(self.GetComponent<Collider>());
			self.name = "FreeBuildIVA water";
			self.layer = gameObject.layer;
			self.transform.SetParent(transform, false);
			self.transform.localPosition = water.center;
			self.transform.localScale = water.size;
			MeshRenderer look = self.GetComponent<MeshRenderer>();
			look.sharedMaterial = wet;
			look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		}

		// "FishCarp1 0.4": which one, and its size
		void Add(InternalModel home, string one, Random dice)
		{
			string[] words = one.Split(' ');
			float size;
			if (words.Length < 2 || !float.TryParse(words[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out size)) size = 0.4f;
			Transform source = Room.Find(home.transform, words[0]);
			if (source == null) throw new Exception("it isn't in " + home.internalName);
			GameObject self = new GameObject("InteriorBuilder fish");
			self.transform.SetParent(transform, false);
			Transform fish = Instantiate(source.gameObject, self.transform, false).transform;
			fish.localPosition = Vector3.zero;
			fish.localRotation = Quaternion.identity;
			SkinnedMeshRenderer looks = fish.GetComponentInChildren<SkinnedMeshRenderer>(true);
			if (looks == null) { Destroy(self); throw new Exception("it has no skin"); }
			foreach (Transform each in self.GetComponentsInChildren<Transform>(true)) { each.gameObject.layer = gameObject.layer; each.gameObject.SetActive(true); }

			// straight, the way it was made
			Transform[] bones = looks.bones;
			Matrix4x4[] rest = looks.sharedMesh.bindposes;
			for (int depth = 0; depth < 4; ++depth)
			{
				for (int i = 0; i < bones.Length && i < rest.Length; ++i)
				{
					if (bones[i] == null || Depth(bones[i], fish) != depth + 1) continue;
					Matrix4x4 at = looks.transform.localToWorldMatrix * rest[i].inverse;
					bones[i].position = at.MultiplyPoint3x4(Vector3.zero);
					bones[i].rotation = Quaternion.LookRotation(at.MultiplyVector(Vector3.forward), at.MultiplyVector(Vector3.up));
				}
			}
			Swimmer swimmer = new Swimmer { Self = self.transform, Looks = looks };
			foreach (Transform bone in bones)
			{
				if (bone == null) continue;
				if (bone.name.StartsWith("FishBody", StringComparison.Ordinal)) { swimmer.Body = bone; swimmer.BodyRest = bone.localRotation; swimmer.BodyUp = bone.InverseTransformDirection(fish.TransformDirection(Vector3.forward)); }
				if (bone.name.StartsWith("FishTail", StringComparison.Ordinal)) { swimmer.Tail = bone; swimmer.TailRest = bone.localRotation; swimmer.TailUp = bone.InverseTransformDirection(fish.TransformDirection(Vector3.forward)); }
			}

			// its nose points along x and its back along z
			Vector3 middle = fish.InverseTransformPoint(looks.transform.TransformPoint(looks.sharedMesh.bounds.center));
			Quaternion turn = Quaternion.Inverse(Quaternion.LookRotation(Vector3.right, Vector3.forward));
			fish.localRotation = turn;
			fish.localScale = Vector3.one * size;
			fish.localPosition = turn * middle * -size;
			looks.updateWhenOffscreen = false;
			looks.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

			float half = Vector3.Scale(looks.sharedMesh.bounds.size, looks.transform.localScale).magnitude * size * 0.4f;
			swimmer.Room = Vector3.Max(water.extents - new Vector3(half, half * 0.45f, half), new Vector3(0.01f, 0.005f, 0.01f));
			swimmer.Start = new Vector3((float)dice.NextDouble(), (float)dice.NextDouble(), (float)dice.NextDouble()) * 6.28f;
			float slow = 0.28f + 0.16f * (float)dice.NextDouble();
			swimmer.Speed = new Vector3(slow, slow * (0.37f + 0.2f * (float)dice.NextDouble()), slow * (1.35f + 0.5f * (float)dice.NextDouble())) * (dice.Next(2) == 0 ? 1 : -1);
			swimmer.Pace = 7 + 3 * (float)dice.NextDouble();
			swimmers.Add(swimmer);
			Swim(swimmer, 0, true);
		}

		static int Depth(Transform bone, Transform top)
		{
			int depth = 0;
			for (Transform t = bone; t != null && t != top; t = t.parent) ++depth;
			return depth;
		}

		Vector3 PlaceOf(Swimmer one, float time)
		{
			return water.center + new Vector3(Mathf.Sin(one.Start.x + one.Speed.x * time) * one.Room.x, Mathf.Sin(one.Start.y + one.Speed.y * time) * one.Room.y, Mathf.Sin(one.Start.z + one.Speed.z * time) * one.Room.z);
		}

		void Swim(Swimmer one, float step, bool atOnce)
		{
			Vector3 now = PlaceOf(one, clock), way = PlaceOf(one, clock + 0.15f) - now;
			one.Self.localPosition = now;
			float fast = way.magnitude / 0.15f;
			way.y *= 0.6f; // they don't stand on their heads
			if (way.sqrMagnitude > 1e-8f)
			{
				Quaternion wanted = Quaternion.LookRotation(way, Vector3.up);
				one.Heading = atOnce ? wanted : Quaternion.Slerp(one.Heading, wanted, 1 - Mathf.Exp(-4 * step));
			}
			one.Self.localRotation = one.Heading;
			one.Wag += step * one.Pace * (0.5f + fast * 9);
			if (one.Body != null) one.Body.localRotation = one.BodyRest * Quaternion.AngleAxis(Mathf.Sin(one.Wag) * 7, one.BodyUp);
			if (one.Tail != null) one.Tail.localRotation = one.TailRest * Quaternion.AngleAxis(Mathf.Sin(one.Wag - 0.9f) * 20, one.TailUp);
		}

		void Update()
		{
			float step = Mathf.Min(Time.deltaTime, 0.05f); // also in time warp
			if (step <= 0) return;
			clock += step;
			foreach (Swimmer one in swimmers) if (one.Looks != null && one.Looks.isVisible) Swim(one, step, false);
		}
	}
}
