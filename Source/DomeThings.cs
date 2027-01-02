// From outside you look right through a dome's glass, but what the player put under it was only there from inside: the game draws
// cabins by themselves, and only for who's in one. So the dome itself shows the same things, in the same places.

using System;
using System.Collections.Generic;
using FreeBuildIVA.Builder;
using UnityEngine;

namespace FreeBuildIVA
{
	static partial class Domes
	{
		const string ThingsName = "FreeBuildIVA things under the dome";

		// Everything with the same paint is one model: a garden is made of dozens, and there can be a lot of gardens
		class Look
		{
			public Mesh Mesh;
			public Material Material;
			public Matrix4x4 Place;
		}

		static readonly Dictionary<string, List<Look>> looks = new Dictionary<string, List<Look>>();
		static readonly Dictionary<Material, Material> outdoors = new Dictionary<Material, Material>();

		static string GlassDome(Part part)
		{
			string cabin = part == null || part.partInfo == null || part.partInfo.internalConfig == null ? null : part.partInfo.internalConfig.GetValue("name");
			return cabin != null && cabin != Demeter && buildings.ContainsKey(cabin) ? cabin : null;
		}

		public static void ShowThings(Part part)
		{
			string cabin = GlassDome(part);
			if (cabin == null) return;
			Transform old = part.transform.Find(ThingsName);
			if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
			ModuleInteriorLayout module = ModuleInteriorLayout.On(part);
			Layout layout = module == null ? null : module.Find(cabin);
			if (layout == null) return;
			GameObject all = null;
			foreach (Change change in layout.Changes)
			{
				if (change.Kind == ChangeKind.Removed || change.Item.Contains("|" + ChairName + "|") && change.Kind == ChangeKind.Moved || change.Device != null && !change.Device.IsBuilt && !Lamp.IsSwitch(change.Device) || IsIndoors(cabin, change.Position)) continue;
				try
				{
					List<Look> own = LooksOf(SourceOf(change));
					if (own.Count == 0) continue;
					if (all == null)
					{
						all = new GameObject(ThingsName);
						all.transform.SetParent(part.transform, false);
					}
					GameObject thing = new GameObject(change.Item);
					thing.transform.SetParent(all.transform, false);
					Vector3 position;
					Quaternion rotation;
					module.Spot(change, out position, out rotation);
					thing.transform.localPosition = position;
					thing.transform.localRotation = rotation;
					thing.transform.localScale = Vector3.one * change.Scale;
					foreach (Look look in own)
					{
						GameObject piece = new GameObject("look");
						piece.transform.SetParent(thing.transform, false);
						piece.transform.localPosition = look.Place.GetColumn(3);
						piece.transform.localRotation = look.Place.rotation;
						piece.transform.localScale = look.Place.lossyScale;
						piece.AddComponent<MeshFilter>().sharedMesh = look.Mesh;
						piece.AddComponent<MeshRenderer>().sharedMaterial = look.Material;
					}
					if (change.Device != null && Lamp.IsLamp(change.Item)) OutsideLamp.Put(thing, part, change);
				}
				catch (Exception error) { Debug.LogError("[FreeBuildIVA] can't show " + change.Item + " from outside: " + error); }
			}
			if (all != null && open.ContainsKey(part)) all.SetActive(false); // someone's inside and sees the real ones
		}

		static void HideThings(Part part, bool isHidden)
		{
			Transform things = part.transform.Find(ThingsName);
			if (things != null) things.gameObject.SetActive(!isHidden);
		}

		// What the cabin came with has a number behind its name
		static string SourceOf(Change change)
		{
			if (change.Kind == ChangeKind.Added || !change.Item.StartsWith("prop:", StringComparison.Ordinal)) return change.Item;
			return change.Item.Substring(0, change.Item.LastIndexOf(':'));
		}

		static readonly Dictionary<string, Bounds> rooms = new Dictionary<string, Bounds>();

		// In the building in the middle, where nobody outside can see it. It's round, or close to it.
		static bool IsIndoors(string cabin, Vector3 at)
		{
			Bounds box;
			if (!rooms.TryGetValue(cabin, out box))
			{
				string mask = buildings[cabin];
				InternalModel usual = mask == null ? null : PartLoader.GetInternalPart(cabin);
				if (usual != null) foreach (MeshFilter filter in usual.GetComponentsInChildren<MeshFilter>(true)) if (filter.name == mask && filter.sharedMesh != null) { box = WallPatch.Transformed(filter.sharedMesh.bounds, Within(filter.transform, usual.transform)); break; }
				rooms[cabin] = box;
			}
			if (box.size.x < 0.1f || at.z < box.min.z + 0.05f || at.z > box.max.z) return false; // (up is -z in there)
			float x = (at.x - box.center.x) / box.extents.x, y = (at.y - box.center.y) / box.extents.y;
			return x * x + y * y < 0.9f;
		}

		static List<Look> LooksOf(string source)
		{
			List<Look> found;
			if (looks.TryGetValue(source, out found)) return found;
			looks[source] = found = new List<Look>();
			GameObject body = Room.MakeBody(source, true, null, null);
			if (body == null) return found;
			try
			{
				body.transform.position = Vector3.zero;
				body.transform.rotation = Quaternion.identity;
				Dictionary<Material, List<CombineInstance>> byPaint = new Dictionary<Material, List<CombineInstance>>();
				foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(false))
				{
					if (!renderer.enabled || Room.IsMask(renderer) || renderer.transform is RectTransform) continue;
					Mesh mesh = Item.MeshOf(renderer);
					Matrix4x4 place = renderer.transform.localToWorldMatrix;
					SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
					if (skinned != null)
					{
						mesh = new Mesh();
						skinned.BakeMesh(mesh);
						place = Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one);
					}
					else if (!(renderer is MeshRenderer)) continue;
					if (mesh == null || mesh.vertexCount == 0) continue;
					Material[] paints = renderer.sharedMaterials;
					for (int i = 0; i < mesh.subMeshCount && paints.Length > 0; ++i)
					{
						Material paint = Outdoors(paints[Mathf.Min(i, paints.Length - 1)]);
						if (paint == null) continue;
						if (!mesh.isReadable || place.determinant < 0) { if (i == 0) found.Add(new Look { Mesh = mesh, Material = paint, Place = place }); continue; }
						List<CombineInstance> list;
						if (!byPaint.TryGetValue(paint, out list)) byPaint.Add(paint, list = new List<CombineInstance>());
						list.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = place });
					}
				}
				foreach (KeyValuePair<Material, List<CombineInstance>> pair in byPaint)
				{
					int points = 0;
					foreach (CombineInstance one in pair.Value) points += one.mesh.vertexCount;
					Mesh all = new Mesh { name = source };
					if (points > 65000) all.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
					all.CombineMeshes(pair.Value.ToArray(), true, true);
					found.Add(new Look { Mesh = all, Material = pair.Key, Place = Matrix4x4.identity });
				}
			}
			finally { UnityEngine.Object.DestroyImmediate(body); }
			return found;
		}

		// Some paints for cabins have the light of that cabin in them. Outside it's the sun that counts.
		static Material Outdoors(Material material)
		{
			if (material == null || material.shader == null) return null;
			Material other;
			if (outdoors.TryGetValue(material, out other) && other != null) return other;
			other = material;
			if (material.shader.name.IndexOf("InternalSpace", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				Texture bumps = material.HasProperty("_BumpMap") ? material.GetTexture("_BumpMap") : null;
				Shader shader = Shader.Find(bumps == null ? "KSP/Diffuse" : "KSP/Bumped");
				if (shader != null)
				{
					other = new Material(shader) { name = material.name, mainTexture = material.mainTexture, mainTextureScale = material.mainTextureScale, mainTextureOffset = material.mainTextureOffset };
					if (bumps != null) other.SetTexture("_BumpMap", bumps);
				}
			}
			else if (material.renderQueue < 2000)
			{
				other = new Material(material);
				other.renderQueue = -1; // FreeIva draws cabins before anything else
			}
			return outdoors[material] = other;
		}

		// A lamp under the glass lights up what's around it, also for who's outside
		class OutsideLamp : MonoBehaviour
		{
			static readonly int glow = Shader.PropertyToID("_EmissiveColor");
			static MaterialPropertyBlock paint;
			Part dome, real;
			string id;
			Light mine, theirs;
			ModuleLight module;
			float lookAgain;
			Color shown = Color.clear;

			public static void Put(GameObject thing, Part dome, Change change)
			{
				OutsideLamp lamp = thing.AddComponent<OutsideLamp>();
				lamp.dome = dome;
				lamp.id = change.Device.Id;
				lamp.mine = new GameObject("light").AddComponent<Light>();
				lamp.mine.transform.SetParent(thing.transform, false);
				lamp.mine.type = LightType.Point;
				lamp.mine.range = 3;
				lamp.mine.shadows = LightShadows.None;
				lamp.mine.cullingMask = 1 << OutsideLayer;
				lamp.mine.enabled = false;
				// what hangs on a wall or lies on the floor shines away from it
				Vector3 middle = Quaternion.Inverse(change.Rotation) * -new Vector3(change.Position.x, change.Position.y, change.Position.z + 1).normalized;
				lamp.mine.transform.localPosition = middle * 0.15f;
			}

			void LateUpdate()
			{
				if (Time.unscaledTime >= lookAgain)
				{
					lookAgain = Time.unscaledTime + 0.5f;
					if (real == null && dome != null)
					{
						real = Devices.Find(dome, id);
						module = real == null ? null : real.FindModuleImplementing<ModuleLight>();
						theirs = null;
						if (real != null) foreach (Light light in real.GetComponentsInChildren<Light>(true)) if (light.GetComponentInParent<Part>() == real) { theirs = light; break; }
					}
				}
				bool isOn = theirs != null && module != null && module.isOn && theirs.enabled && theirs.gameObject.activeInHierarchy && theirs.intensity > 0.01f;
				Color colour = !isOn ? Color.black : module.disableColorPicker ? theirs.color : new Color(module.lightR, module.lightG, module.lightB);
				colour.a = 1;
				if (colour == shown) return;
				shown = colour;
				mine.enabled = isOn;
				mine.color = colour;
				mine.intensity = 0.9f;
				if (paint == null) paint = new MaterialPropertyBlock();
				foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
				{
					if (renderer.sharedMaterial == null || !renderer.sharedMaterial.HasProperty(glow)) continue;
					Color usual = renderer.sharedMaterial.GetColor(glow);
					renderer.GetPropertyBlock(paint);
					paint.SetColor(glow, (usual.maxColorComponent < 0.05f ? Color.white : usual) * colour);
					renderer.SetPropertyBlock(paint);
				}
			}
		}
	}
}
