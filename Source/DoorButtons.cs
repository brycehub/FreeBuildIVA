// The sliding doors in the habitation dome have no handle but a button on the wall next to them, one on each side. Where there's no wall
// beside a door, like at the ends of the corridor, it's on the wall right in front of it. Click it, or press F as with any other door:
// FreeIva shows what that does while you look at a button or through the doorway, whether the door is there or in the wall.

using System;
using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA
{
	static partial class Domes
	{
		class Spot
		{
			public Vector3 At, Normal; // in the cabin's space
			public bool IsOutside; // on the building itself
		}

		class Buttons
		{
			public Vector3 Door;
			public readonly List<Spot> Spots = new List<Spot>();
		}

		const float ButtonHalf = 0.028f, ButtonHigh = 0.036f, ButtonAside = 0.335f, InDoorway = 0.1f;
		static List<Buttons> besides;
		static Mesh plateShape, knobShape;
		static Material plateLook, knobLook, plateLookOutside, knobLookOutside;

		static bool IsInnerDoor(FreeIvaHatch hatch) { return string.IsNullOrEmpty(hatch.attachNodeId) && hatch.name.Contains("NF_HTCH_IVA_Cabin"); }

		static void SlideDoors(InternalModel model, Part part)
		{
			if (besides == null) besides = FindSpots(PartLoader.GetInternalPart(model.internalName) ?? model, part);
			foreach (FreeIvaHatch hatch in model.GetComponentsInChildren<FreeIvaHatch>(true))
			{
				if (!IsInnerDoor(hatch)) continue;
				SlidingDoor.Add(hatch);
				if (hatch.GetComponent<SlidingDoor>() == null) continue;
				Matrix4x4 frame = Within(hatch.transform, model.transform);
				Vector3 at = frame.MultiplyPoint3x4(Vector3.zero);
				List<Transform> aims = new List<Transform>();
				foreach (float side in new[] { -InDoorway, InDoorway }) aims.Add(Aim(hatch.transform, new Vector3(side, 0, 0)));
				foreach (Buttons beside in besides)
				{
					if (Vector3.Distance(beside.Door, at) > 0.02f) continue;
					foreach (Spot spot in beside.Spots)
					{
						Transform aim = Aim(hatch.transform, frame.inverse.MultiplyPoint3x4(spot.At + spot.Normal * 0.05f));
						aim.name = ButtonAim;
						aims.Add(aim);
						PutButton(model, hatch, spot);
					}
				}
				if (Doorway.handlesField != null) Doorway.handlesField.SetValue(hatch, aims.ToArray());
			}
		}

		const string ButtonAim = Own + " button aim";

		// Whether you look straight at this button. Then it's this door you mean, however close the others are.
		public static bool IsPointedAt(Transform aim)
		{
			if (aim.name != ButtonAim || InternalCamera.Instance == null) return false;
			Transform eye = InternalCamera.Instance.transform;
			Vector3 to = aim.position - eye.position;
			return Vector3.Cross(to, eye.forward).magnitude < 0.07f && Vector3.Dot(to, eye.forward) > 0;
		}

		static Transform Aim(Transform hatch, Vector3 at)
		{
			Transform aim = new GameObject(Own + " aim").transform;
			aim.SetParent(hatch, false);
			aim.localPosition = at;
			return aim;
		}

		static void PutButton(InternalModel model, FreeIvaHatch hatch, Spot spot)
		{
			if (plateShape == null)
			{
				Vector3[] back = Ring(Vector3.zero, Vector3.right, Vector3.up, ButtonHalf, ButtonHigh, 0.006f, 0.006f), front = Ring(Vector3.forward * 0.007f, Vector3.right, Vector3.up, ButtonHalf - 0.002f, ButtonHigh - 0.002f, 0.006f, 0.006f);
				plateShape = Block("button plate", back, front);
				knobShape = Block("button", Circle(0.006f, 0.017f), Circle(0.013f, 0.015f));
			}
			if (plateLook == null)
			{
				Shader plain = Shader.Find("KSP/Diffuse"), bright = Shader.Find("KSP/UnlitColor") ?? Shader.Find("Unlit/Color") ?? plain;
				plateLook = new Material(plain) { name = "FreeBuildIVA button plate", color = new Color(0.85f, 0.85f, 0.85f) };
				knobLook = new Material(bright) { name = "FreeBuildIVA button", color = new Color(0.33f, 0.72f, 0.42f) };
				// on the building, FreeIva's own mask would cut through them
				plateLookOutside = new Material(plateLook) { renderQueue = InternalModuleFreeIva.CURRENT_PART_RENDER_QUEUE };
				knobLookOutside = new Material(knobLook) { renderQueue = InternalModuleFreeIva.CURRENT_PART_RENDER_QUEUE };
			}
			const int clickable = 20; // the layer FreeIva has handles in: they don't get in anyone's way
			Transform plate = Show(model, Own + " button", plateShape, spot.IsOutside ? plateLookOutside : plateLook, clickable).transform;
			plate.localPosition = spot.At;
			plate.localRotation = Quaternion.LookRotation(spot.Normal, Vector3.back); // up is -z in a dome
			Transform knob = Show(model, Own + " button", knobShape, spot.IsOutside ? knobLookOutside : knobLook, clickable).transform;
			knob.SetParent(plate, false);
			if (!HighLogic.LoadedSceneIsFlight) return;
			BoxCollider box = plate.gameObject.AddComponent<BoxCollider>();
			box.size = new Vector3(ButtonHalf * 2.4f, ButtonHigh * 2.4f, 0.03f);
			box.center = Vector3.forward * 0.01f;
			plate.gameObject.AddComponent<ClickWatcher>().AddMouseDownAction(() => Press(hatch));
		}

		static void Press(FreeIvaHatch hatch)
		{
			if (hatch == null) return;
			FreeIvaHatch.Interaction what = hatch.GetInteraction();
			if (FreeIvaHatch.InteractionAllowed(what)) hatch.SetDesiredOpen(!hatch.DesiredOpen);
			else KerbalIvaAddon.PostHatchInteractionMessage(what);
		}

		static Vector3[] Circle(float height, float size)
		{
			Vector3[] points = new Vector3[16];
			for (int i = 0; i < points.Length; ++i)
			{
				float turn = Mathf.PI * 2 * i / points.Length;
				points[i] = new Vector3(Mathf.Cos(turn) * size, Mathf.Sin(turn) * size, height);
			}
			return points;
		}

		// The sides from one ring to the other, and a lid on the second one, which is in front (+z)
		static Mesh Block(string name, Vector3[] back, Vector3[] front)
		{
			Mesh sides = Strip(name, back, front, at => new Vector3(at.x, at.y, 0));
			List<Vector3> points = new List<Vector3>(sides.vertices), normals = new List<Vector3>(sides.normals);
			List<int> triangles = new List<int>(sides.triangles);
			int first = points.Count;
			foreach (Vector3 point in front) { points.Add(point); normals.Add(Vector3.forward); }
			for (int i = 2; i < front.Length; ++i)
			{
				bool isRight = Vector3.Cross(front[i - 1] - front[0], front[i] - front[0]).z > 0;
				triangles.Add(first);
				triangles.Add(first + (isRight ? i - 1 : i));
				triangles.Add(first + (isRight ? i : i - 1));
			}
			Mesh mesh = new Mesh { name = name };
			mesh.SetVertices(points);
			mesh.SetNormals(normals);
			mesh.SetUVs(0, new List<Vector2>(new Vector2[points.Count]));
			mesh.SetTriangles(triangles, 0);
			mesh.RecalculateBounds();
			UnityEngine.Object.Destroy(sides);
			return mesh;
		}

		// ---- where there's a wall for it ----

		static List<Buttons> FindSpots(InternalModel cabin, Part part)
		{
			List<Buttons> found = new List<Buttons>();
			List<Vector3[]> inside = new List<Vector3[]>(), outside = new List<Vector3[]>();
			foreach (MeshFilter filter in cabin.GetComponentsInChildren<MeshFilter>(true))
			{
				MeshRenderer look = filter.GetComponent<MeshRenderer>();
				if (look == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable || filter.name.StartsWith(Own, StringComparison.Ordinal) || Builder.Room.IsMask(look) || IsOfHatch(filter.transform)) continue;
				AddWalls(inside, filter.sharedMesh, Within(filter.transform, cabin.transform));
			}
			Part usual = part == null || part.partInfo == null ? null : part.partInfo.partPrefab;
			if (usual != null) foreach (MeshFilter filter in usual.FindModelComponents<MeshFilter>())
			{
				if (filter.sharedMesh == null || !filter.sharedMesh.isReadable || filter.GetComponent<MeshRenderer>() == null || filter.name.StartsWith("Dome", StringComparison.Ordinal)) continue;
				AddWalls(outside, WithInnerDoors(cabin, filter, usual), Matrix4x4.Rotate(Quaternion.Inverse(toPart)) * Within(filter.transform, usual.transform));
			}
			List<Door> outer = DoorsOf(cabin);
			foreach (FreeIvaHatch hatch in cabin.GetComponentsInChildren<FreeIvaHatch>(true))
			{
				if (!IsInnerDoor(hatch)) continue;
				Matrix4x4 frame = Within(hatch.transform, cabin.transform);
				Buttons beside = new Buttons { Door = frame.MultiplyPoint3x4(Vector3.zero) };
				found.Add(beside);
				Vector3 through = frame.MultiplyVector(Vector3.right).normalized, along = frame.MultiplyVector(Vector3.forward).normalized;
				for (int side = -1; side <= 1; side += 2)
				{
					Vector3 away = through * side;
					float deep = -1;
					foreach (Door door in outer) if (Vector3.Distance(door.Frame, beside.Door) < 0.02f && Vector3.Dot(door.Away, away) > 0.5f) deep = door.Deep;
					bool isOutside = deep >= 0;
					List<Vector3[]> walls = Near(isOutside ? outside : inside, beside.Door, 1.4f);
					Vector3 front = beside.Door + away * (isOutside ? deep + 0.25f : 0.13f);
					Spot spot = null;
					// next to it, first on the side it doesn't slide into
					foreach (float higher in new[] { 0, -0.035f, 0.035f, -0.07f })
						foreach (int turn in new[] { -1, 1 }) if (spot == null) spot = OnWall(walls, front, along * turn * ButtonAside + Vector3.forward * higher, -away, isOutside ? 0.6f : 0.2f);
					// or around the corner, in front of the door
					if (spot == null) foreach (int turn in new[] { -1, 1 })
					{
						Spot here = OnWall(walls, front, Vector3.zero, along * turn, 0.45f);
						if (here != null && (spot == null || Alone(found, here) > Alone(found, spot))) spot = here;
					}
					if (spot == null) { OpenDoorways.Log("no wall for a button at the door at " + beside.Door.ToString("F2")); continue; }
					spot.IsOutside = isOutside;
					beside.Spots.Add(spot);
				}
			}
			return found;
		}

		// (the game's way to ask this skips everything that's switched off, and a blueprint is)
		static bool IsOfHatch(Transform piece)
		{
			for (Transform t = piece; t != null; t = t.parent) if (t.GetComponent<FreeIvaHatch>() != null) return true;
			return false;
		}

		// How far it is to the nearest other button: two next to each other would be confusing
		static float Alone(List<Buttons> others, Spot spot)
		{
			float nearest = float.MaxValue;
			foreach (Buttons other in others) foreach (Spot one in other.Spots) nearest = Mathf.Min(nearest, Vector3.Distance(one.At, spot.At));
			return nearest;
		}

		static void AddWalls(List<Vector3[]> walls, Mesh mesh, Matrix4x4 toCabin)
		{
			Vector3[] points = mesh.vertices;
			for (int i = 0; i < points.Length; ++i) points[i] = toCabin.MultiplyPoint3x4(points[i]);
			int[] triangles = mesh.triangles;
			for (int i = 0; i + 2 < triangles.Length; i += 3) walls.Add(new[] { points[triangles[i]], points[triangles[i + 1]], points[triangles[i + 2]] });
		}

		static List<Vector3[]> Near(List<Vector3[]> walls, Vector3 at, float distance)
		{
			List<Vector3[]> near = new List<Vector3[]>();
			foreach (Vector3[] wall in walls)
			{
				Bounds box = new Bounds(wall[0], Vector3.zero);
				box.Encapsulate(wall[1]);
				box.Encapsulate(wall[2]);
				if (box.SqrDistance(at) < distance * distance) near.Add(wall);
			}
			return near;
		}

		// A flat bit of wall that way, as big as a button, with nothing between it and where you stand
		static Spot OnWall(List<Vector3[]> walls, Vector3 from, Vector3 aside, Vector3 way, float furthest)
		{
			if (aside != Vector3.zero && Distance(walls, from, aside.normalized) < aside.magnitude + ButtonHalf) return null;
			Vector3 middle = from + aside, wide = Vector3.Cross(way, Vector3.forward).normalized;
			float least = float.MaxValue, most = 0;
			for (int i = 0; i < 5; ++i)
			{
				Vector3 at = middle + (i == 4 ? Vector3.zero : wide * ButtonHalf * ((i & 1) * 2 - 1) + Vector3.forward * ButtonHigh * ((i & 2) - 1));
				float far = Distance(walls, at, way);
				least = Mathf.Min(least, far);
				most = Mathf.Max(most, far);
			}
			if (most > furthest || most - least > 0.012f) return null;
			return new Spot { At = middle + way * least, Normal = -way };
		}
	}
}
