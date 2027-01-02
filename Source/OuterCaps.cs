using System;
using System.Collections.Generic;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA
{
	// Looking through an open doorway, the next part's outer end cap stands between you and its windows, so they
	// look black until you walk in. Two joined parts press those caps together where nobody outside can see them,
	// so while someone is inside, they can go.
	class OuterCaps
	{
		internal const int Directions = 48;
		const float Deepest = 0.7f, Furthest = 0.4f;

		class Skin
		{
			public MeshFilter Filter;
			public Mesh Original, Cut;
		}

		class Opened
		{
			public readonly List<Skin> Skins = new List<Skin>();
			public readonly List<FreeIvaHatch> Hatches = new List<FreeIvaHatch>();
			public int Tries;
			public float TryAgainAt;
		}

		readonly Dictionary<Part, Opened> parts = new Dictionary<Part, Opened>();
		readonly Dictionary<Part, List<FreeIvaHatch>> wanted = new Dictionary<Part, List<FreeIvaHatch>>();
		readonly List<Part> finished = new List<Part>();

		// Call with every hatch that can be looked through right now. An empty list puts everything back.
		public void Update(IEnumerable<FreeIvaHatch> open)
		{
			foreach (List<FreeIvaHatch> list in wanted.Values) list.Clear();
			foreach (FreeIvaHatch hatch in open)
			{
				if (hatch.part == null || hatch.ConnectedHatch == null || hatch.ConnectedHatch.part == null) continue;
				List<FreeIvaHatch> list;
				if (!wanted.TryGetValue(hatch.part, out list)) wanted.Add(hatch.part, list = new List<FreeIvaHatch>());
				list.Add(hatch);
			}

			finished.Clear();
			foreach (KeyValuePair<Part, Opened> pair in parts)
			{
				List<FreeIvaHatch> list;
				if (pair.Key == null || !wanted.TryGetValue(pair.Key, out list) || !Same(list, pair.Value.Hatches)) finished.Add(pair.Key);
			}
			foreach (Part part in finished)
			{
				PutBack(parts[part]);
				parts.Remove(part);
			}
			foreach (KeyValuePair<Part, List<FreeIvaHatch>> pair in wanted)
			{
				if (pair.Key == null || pair.Value.Count == 0) continue;
				Opened opened;
				if (!parts.TryGetValue(pair.Key, out opened))
				{
					opened = new Opened();
					opened.Hatches.AddRange(pair.Value);
					parts.Add(pair.Key, opened);
				}
				// just after the view switches inside, things may still be on their way to the right place
				else if (opened.Skins.Count > 0 || opened.Tries >= 4 || Time.unscaledTime < opened.TryAgainAt) continue;
				++opened.Tries;
				opened.TryAgainAt = Time.unscaledTime + 1.5f;
				try { Cut(pair.Key, opened); }
				catch (Exception e) { OpenDoorways.Log("couldn't clear the view out of " + pair.Key.name + ": " + e.Message); }
			}
		}

		static bool Same(List<FreeIvaHatch> a, List<FreeIvaHatch> b)
		{
			if (a.Count != b.Count) return false;
			foreach (FreeIvaHatch hatch in a) if (!b.Contains(hatch)) return false;
			return true;
		}

		static void PutBack(Opened opened)
		{
			foreach (Skin skin in opened.Skins)
			{
				PutBack(skin.Filter, skin.Original, skin.Cut);
				UnityEngine.Object.Destroy(skin.Cut);
			}
		}

		// Another mod may have asked for the part's mesh in the meantime. Unity gives it a copy and hangs that into the part as well,
		// so it isn't the one I made any more, but it has the same hole.
		internal static void PutBack(MeshFilter filter, Mesh original, Mesh cut)
		{
			if (filter == null || original == null) return;
			Mesh now = filter.sharedMesh;
			if (now != cut)
			{
				bool isCopy = IsCopy(now, cut);
				Part part = filter.GetComponentInParent<Part>();
				OpenDoorways.Log((isCopy ? "another mod made a copy of " : "another mod changed ") + filter.name + " of " + (part == null ? "a part" : part.name) + " while it was open" + (isCopy ? ", closed it all the same" : ", left it that way: " + (now == null ? "nothing" : now.name + " with " + now.vertexCount + " points, mine has " + (cut == null ? 0 : cut.vertexCount))));
				if (!isCopy) return;
			}
			filter.sharedMesh = original;
		}

		static bool IsCopy(Mesh mesh, Mesh of)
		{
			if (mesh == null || of == null || mesh.vertexCount != of.vertexCount || mesh.subMeshCount != of.subMeshCount) return false;
			for (int i = 0; i < of.subMeshCount; ++i) if (mesh.GetIndexCount(i) != of.GetIndexCount(i)) return false;
			return true;
		}

		// ---- finding the caps ----

		// Where two parts meet, seen from one of them: Z points out of it
		internal static bool JointOf(FreeIvaHatch hatch, out Matrix4x4 worldToJoint)
		{
			worldToJoint = Matrix4x4.identity;
			Part part = hatch.part;
			Vector3 at = InternalSpace.InternalToWorld(hatch.transform.position), way = Vector3.zero;
			if (hatch.tubeTransform != null) way = InternalSpace.InternalToWorld(Quaternion.LookRotation(hatch.tubeTransform.TransformDirection(Vector3.down))) * Vector3.forward;
			AttachNode node = string.IsNullOrEmpty(hatch.attachNodeId) ? null : part.FindAttachNode(hatch.attachNodeId);
			if (node != null)
			{
				Vector3 out1 = part.transform.TransformDirection(node.orientation);
				way = out1;
				// the attachment point is exact, unless something has moved it away from the hatch
				Vector3 exact = part.transform.TransformPoint(node.position);
				if (Vector3.Distance(exact, at) < 0.7f) at = exact;
			}
			if (way == Vector3.zero) way = InternalSpace.InternalToWorld(hatch.ConnectedHatch.transform.position) - at;
			if (way.sqrMagnitude < 1e-6f) return false;
			worldToJoint = Matrix4x4.TRS(at, Quaternion.LookRotation(way, Mathf.Abs(Vector3.Dot(way.normalized, part.transform.up)) > 0.9f ? part.transform.forward : part.transform.up), Vector3.one).inverse;
			return true;
		}

		internal static List<MeshFilter> MeshesOf(Part part)
		{
			List<MeshFilter> found = new List<MeshFilter>();
			Transform model = part.transform.Find("model") ?? part.transform;
			foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(false))
			{
				MeshFilter filter = renderer.GetComponent<MeshFilter>();
				if (renderer.enabled && filter != null && filter.sharedMesh != null && filter.sharedMesh.isReadable && renderer.GetComponentInParent<Part>() == part) found.Add(filter);
			}
			return found;
		}

		// How far the part's hull reaches in each direction at the joint
		internal static float[] Outline(List<MeshFilter> meshes, Matrix4x4 worldToJoint, float outward)
		{
			float[] reach = new float[Directions];
			foreach (MeshFilter filter in meshes)
			{
				Matrix4x4 toJoint = worldToJoint * filter.transform.localToWorldMatrix;
				foreach (Vector3 vertex in filter.sharedMesh.vertices)
				{
					Vector3 p = toJoint.MultiplyPoint3x4(vertex);
					if (p.z * outward < -0.5f || p.z * outward > 0.15f) continue;
					int i = Direction(p);
					reach[i] = Mathf.Max(reach[i], Mathf.Sqrt(p.x * p.x + p.y * p.y));
				}
			}
			// corners only fall in some directions; the ones between get the distance in between
			float[] filled = new float[Directions];
			for (int i = 0; i < Directions; ++i)
			{
				int back = 0, ahead = 0;
				while (back < Directions && reach[(i - back + Directions) % Directions] == 0) ++back;
				while (ahead < Directions && reach[(i + ahead) % Directions] == 0) ++ahead;
				if (back == Directions) return null;
				float a = reach[(i - back + Directions) % Directions], b = reach[(i + ahead) % Directions];
				filled[i] = back + ahead == 0 ? a : Mathf.Lerp(a, b, back / (float)(back + ahead));
			}
			return filled;
		}

		static int Direction(Vector3 p)
		{
			int i = (int)((Mathf.Atan2(p.y, p.x) / (2 * Mathf.PI) + 1) * Directions);
			return ((i % Directions) + Directions) % Directions;
		}

		static void Cut(Part part, Opened opened)
		{
			List<MeshFilter> meshes = MeshesOf(part);
			Dictionary<MeshFilter, HashSet<int>> gone = new Dictionary<MeshFilter, HashSet<int>>();
			foreach (FreeIvaHatch hatch in opened.Hatches)
			{
				Matrix4x4 worldToJoint;
				if (!JointOf(hatch, out worldToJoint)) continue;
				float[] mine = Outline(meshes, worldToJoint, 1), theirs = Outline(MeshesOf(hatch.ConnectedHatch.part), worldToJoint, -1);
				if (mine == null || theirs == null) continue;
				// a wider part's cap still shows from outside where it sticks out past the other one
				for (int i = 0; i < Directions; ++i) mine[i] = Mathf.Min(mine[i], theirs[i]);
				foreach (MeshFilter filter in meshes)
				{
					HashSet<int> found;
					if (!gone.TryGetValue(filter, out found)) gone.Add(filter, found = new HashSet<int>());
					FindCap(filter.sharedMesh, worldToJoint * filter.transform.localToWorldMatrix, mine, found);
				}
			}

			foreach (KeyValuePair<MeshFilter, HashSet<int>> pair in gone)
			{
				if (pair.Value.Count == 0) continue;
				Mesh original = pair.Key.sharedMesh, cut = UnityEngine.Object.Instantiate(original);
				cut.name = original.name;
				int first = 0;
				for (int s = 0; s < original.subMeshCount; ++s)
				{
					int[] triangles = original.GetTriangles(s);
					List<int> kept = new List<int>(triangles.Length);
					for (int i = 0; i + 2 < triangles.Length; i += 3)
					{
						if (pair.Value.Contains(first + i)) continue;
						kept.Add(triangles[i]);
						kept.Add(triangles[i + 1]);
						kept.Add(triangles[i + 2]);
					}
					first += triangles.Length;
					cut.SetTriangles(kept, s, false);
				}
				opened.Skins.Add(new Skin { Filter = pair.Key, Original = original, Cut = cut });
				pair.Key.sharedMesh = cut;
			}
		}

		static void FindCap(Mesh mesh, Matrix4x4 toJoint, float[] limit, HashSet<int> found)
		{
			Vector3[] vertices = mesh.vertices;
			for (int i = 0; i < vertices.Length; ++i) vertices[i] = toJoint.MultiplyPoint3x4(vertices[i]);
			bool isMirrored = toJoint.determinant < 0;
			int first = 0;
			for (int s = 0; s < mesh.subMeshCount; ++s)
			{
				int[] triangles = mesh.GetTriangles(s);
				for (int i = 0; i + 2 < triangles.Length; i += 3)
				{
					Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
					float low = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), high = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
					if (low < -Deepest || high > Furthest) continue;
					Vector3 middle = (a + b + c) / 3, normal = Vector3.Cross(b - a, c - a).normalized;
					if (isMirrored) normal = -normal;
					float out2 = Mathf.Sqrt(middle.x * middle.x + middle.y * middle.y);
					if (out2 > limit[Direction(middle)] * 0.985f) continue;
					bool facesOut = normal.z > 0.35f;
					// the sides of a recess in the cap face inwards; the hull itself faces outwards
					float around = out2 < 1e-4f ? 0 : (normal.x * middle.x + normal.y * middle.y) / out2;
					bool isRecess = normal.z > -0.35f && low > -0.5f && around < 0.3f;
					if (facesOut || isRecess) found.Add(first + i);
				}
				first += triangles.Length;
			}
		}
	}
}
