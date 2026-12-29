// The inside of a flexible docking port (Flexible Docking by DMagic). Its end can be pushed aside and tilted, so there's no model for
// this: a soft tunnel is drawn from the cabin it sits on to wherever the end is right now, and drawn again whenever that moves.
// The walls you bump into are drawn along with it. The two hatches are FreeIva's own, one of them rides on the moving end.

using System;
using System.Collections.Generic;
using System.Reflection;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA
{
	// Never rename this: FlexPorts.cfg asks for it by name
	public class FlexTunnel : InternalModule
	{
		[KSPField] public float radius = 0.4f; // of the tunnel
		[KSPField] public float baseOpening = 0.36f, endOpening = 0.4f; // of the hatches at both ends, if they're narrower than that
		[KSPField] public float inset = 0.1f; // from the end of the port to its hatch
		[KSPField] public string texture = "FreeBuildIVA/Models/fbi-tube", glow = "FreeBuildIVA/Models/fbi-tube-glow";

		const int Sides = 28, SolidSides = 14, RingsPerFold = 4, Kerbals = 16, Visible = 20, Grips = 9;
		const float Fold = 0.075f, Deep = 0.022f, Straight = 0.06f, Narrowest = 0.27f; // a kerbal with a helmet on needs 0.225
		static readonly Quaternion turn = Quaternion.Euler(90, 0, 180); // how a cabin's own space is turned from its part's

		static readonly MethodInfo fitTube = typeof(FreeIvaHatch).GetMethod("SetTubeScale", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

		FreeIvaHatch end, start;
		Mesh collar;
		MeshCollider rim;
		FreeIvaHatch collarOf;
		Transform tip;
		Mesh skin, solid;
		MeshCollider wall;
		Light lamp;
		Material material;
		readonly List<BoxCollider> grips = new List<BoxCollider>();
		Vector3 drawnAt, drawnWay;
		FreeIvaHatch drawnTo;
		int folds;
		bool isBroken;

		public static bool IsPort(Part part)
		{
			ConfigNode config = part == null || part.partInfo == null ? null : part.partInfo.internalConfig;
			string name = config == null ? null : config.GetValue("name");
			return name != null && name.StartsWith("FreeBuildIVA_FlexTube", StringComparison.Ordinal);
		}

		// The end at the cabin, which has no door of its own
		public static bool IsStart(FreeIvaHatch hatch) { return IsIn(hatch) && string.IsNullOrEmpty(hatch.dockingPortNodeName); }

		public static bool IsIn(FreeIvaHatch hatch) { return hatch != null && hatch.internalModel != null && hatch.internalModel.GetComponentInChildren<FlexTunnel>(true) != null; }

		void Start()
		{
			if (!HighLogic.LoadedSceneIsFlight) return;
			foreach (ModuleDockingNode port in part.Modules.GetModules<ModuleDockingNode>()) if (port.nodeTransform != null) { tip = port.nodeTransform; break; }
			foreach (FreeIvaHatch hatch in internalModel.GetComponentsInChildren<FreeIvaHatch>(true)) if (!string.IsNullOrEmpty(hatch.dockingPortNodeName)) end = hatch; else start = hatch;
			if (tip == null || end == null)
			{
				isBroken = true;
				OpenDoorways.Log("no way through " + part.partInfo.title + ": it has " + (tip == null ? "no docking point" : "no hatch"));
			}
		}

		void LateUpdate()
		{
			if (isBroken || tip == null || end == null || part == null || !HighLogic.LoadedSceneIsFlight) return;
			Vector3 at = Quaternion.Inverse(turn) * part.transform.InverseTransformPoint(tip.position);
			Vector3 way = (Quaternion.Inverse(turn) * part.transform.InverseTransformDirection(tip.forward)).normalized;
			bool hasMoved = skin == null || (at - drawnAt).sqrMagnitude > 1e-6f || Vector3.Dot(way, drawnWay) < 0.999998f;
			bool isNewCabin = start != null && start.ConnectedHatch != collarOf;
			if (!hasMoved && !isNewCabin && drawnTo == end.ConnectedHatch) return;
			try
			{
				if (hasMoved) Draw(at, way);
				drawnAt = at;
				drawnWay = way;
				drawnTo = end.ConnectedHatch;
				if (isNewCabin) { collarOf = start.ConnectedHatch; DrawCollar(); }
				// the short tunnel between the two hatches has to reach the other port again
				if (fitTube != null)
				{
					fitTube.Invoke(end, null);
					if (drawnTo != null) fitTube.Invoke(drawnTo, null);
					if (isNewCabin && collarOf != null) fitTube.Invoke(collarOf, null);
				}
			}
			catch (Exception error)
			{
				isBroken = true;
				Debug.LogError("[FreeBuildIVA] couldn't draw the inside of " + part.partInfo.title + ": " + error);
			}
		}

		void OnDestroy()
		{
			if (skin != null) Destroy(skin);
			if (solid != null) Destroy(solid);
			if (collar != null) Destroy(collar);
		}

		// ---- the way it goes ----

		struct Arc { public Vector3 From, Way, Side; public float Radius, Length; } // Radius 0: straight on. Side points to the middle of the circle.

		static Arc ArcTo(Vector3 from, Vector3 way, Vector3 to)
		{
			Vector3 step = to - from, side = step - way * Vector3.Dot(step, way);
			Arc arc = new Arc { From = from, Way = way, Length = step.magnitude };
			float aside = side.magnitude;
			if (aside < 1e-4f) return arc;
			arc.Side = side / aside;
			arc.Radius = step.sqrMagnitude / (2 * aside);
			arc.Length = arc.Radius * 2 * Mathf.Atan2(aside, Vector3.Dot(step, way));
			return arc;
		}

		static void Along(Arc arc, float far, out Vector3 at, out Vector3 way)
		{
			if (arc.Radius <= 0) { at = arc.From + arc.Way * far; way = arc.Way; return; }
			float angle = far / arc.Radius;
			at = arc.From + (arc.Way * Mathf.Sin(angle) + arc.Side * (1 - Mathf.Cos(angle))) * arc.Radius;
			way = arc.Way * Mathf.Cos(angle) + arc.Side * Mathf.Sin(angle);
		}

		// Straight for a bit at both ends, and two arcs that go over into each other in between: nothing bends more gently
		static List<Arc> Path(Vector3 a, Vector3 wayA, Vector3 b, Vector3 wayB)
		{
			float lead = Mathf.Min(Straight, (b - a).magnitude * 0.2f);
			Vector3 p = a + wayA * lead, q = b - wayB * lead, v = q - p, sum = wayA + wayB;
			float along = Vector3.Dot(v, sum), rest = 2 * (1 - Vector3.Dot(wayA, wayB)), d;
			if (rest > 1e-5f) d = (-along + Mathf.Sqrt(along * along + rest * v.sqrMagnitude)) / rest;
			else d = v.sqrMagnitude / Mathf.Max(1e-4f, 4 * Vector3.Dot(v, wayB));
			Vector3 middle = (p + q + (wayA - wayB) * d) * 0.5f;
			Arc back = ArcTo(q, -wayB, middle); // the second one is easier to find from its far end
			Vector3 at, way;
			Along(back, back.Length, out at, out way);
			Arc second = ArcTo(middle, -way, q);
			return new List<Arc> { new Arc { From = a, Way = wayA, Length = lead }, ArcTo(p, wayA, middle), second, new Arc { From = q, Way = wayB, Length = lead } };
		}

		struct Ring { public Vector3 At, Way, Right, Up; public float Radius, Far; }

		// Places along the way, evenly spread. The directions around it are carried along, so it doesn't twist.
		List<Ring> Rings(List<Arc> path, int count)
		{
			float length = 0;
			foreach (Arc arc in path) length += arc.Length;
			List<Ring> rings = new List<Ring>();
			Vector3 right = Vector3.zero, last = Vector3.zero;
			for (int i = 0; i <= count; ++i)
			{
				float far = length * i / count, left = far;
				int n = 0;
				while (n < path.Count - 1 && left > path[n].Length) left -= path[n++].Length;
				Ring ring = new Ring { Far = far };
				Along(path[n], left, out ring.At, out ring.Way);
				if (i == 0) right = Vector3.Cross(ring.Way, Mathf.Abs(ring.Way.y) > 0.9f ? Vector3.right : Vector3.up);
				else right = Quaternion.FromToRotation(last, ring.Way) * right;
				right = (right - ring.Way * Vector3.Dot(right, ring.Way)).normalized;
				last = ring.Way;
				ring.Right = right;
				ring.Up = Vector3.Cross(ring.Way, right);
				ring.Radius = radius;
				rings.Add(ring);
			}
			// in a bend that's tighter than the tunnel is wide its walls would fold through each other
			foreach (Arc arc in path)
			{
				if (arc.Radius <= 0) continue;
				float most = Mathf.Max(Narrowest, arc.Radius * 0.85f);
				if (most >= radius) continue;
				for (int i = 0; i < rings.Count; ++i) { Ring ring = rings[i]; ring.Radius = Mathf.Min(ring.Radius, most); rings[i] = ring; }
			}
			return rings;
		}

		// ---- the wall around the start of it ----

		// The cabin's doorway can be a lot bigger than the tunnel, and then you could look outside past it, or fall out. So there's a
		// wall around the tunnel, in the shape of the cabin's own hull: it covers any doorway and never sticks out anywhere.
		void DrawCollar()
		{
			if (collar == null)
			{
				collar = new Mesh { name = "flexible tunnel collar" };
				GameObject body = new GameObject("FreeBuildIVA flexible tunnel collar") { layer = Visible };
				body.transform.SetParent(internalModel.transform, false);
				body.AddComponent<MeshFilter>().sharedMesh = collar;
				MeshRenderer renderer = body.AddComponent<MeshRenderer>();
				renderer.sharedMaterial = material;
				renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
				GameObject hard = new GameObject("FreeBuildIVA flexible tunnel collar walls") { layer = Kerbals };
				hard.transform.SetParent(internalModel.transform, false);
				rim = hard.AddComponent<MeshCollider>();
			}
			collar.Clear();
			rim.sharedMesh = null;
			if (collarOf == null || collarOf.part == null) return;

			Vector3 at = Base, way = Quaternion.Inverse(turn) * Vector3.up;
			Matrix4x4 toJoint;
			float[] reach = null;
			if (OuterCaps.JointOf(collarOf, out toJoint)) reach = OuterCaps.Outline(OuterCaps.MeshesOf(collarOf.part), toJoint, 1);
			Matrix4x4 toHere = Matrix4x4.Rotate(Quaternion.Inverse(turn)) * part.transform.worldToLocalMatrix * toJoint.inverse;
			// Most hatches have a short tunnel of their own that reaches up to here. For the others it goes back to where the hatch is, so
			// there's no gap to look through sideways. Not all the way, or its edge would stick out of the cabin's end wall.
			float back = collarOf.tubeTransform != null ? 0 : Mathf.Clamp(Vector3.Dot(at - internalModel.transform.InverseTransformPoint(collarOf.transform.position), way) - 0.03f, 0, 0.6f);

			float widest = WidestOf(collarOf, at, way);
			const int count = OuterCaps.Directions;
			List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
			List<Vector2> uv = new List<Vector2>();
			List<int> triangles = new List<int>();
			Vector3 right = Vector3.Cross(way, Vector3.up).normalized, up = Vector3.Cross(way, right);
			for (int k = 0; k <= count; ++k)
			{
				float angle = 2 * Mathf.PI * k / count, far = Mathf.Max(radius + 0.03f, Mathf.Min(widest, reach == null ? widest : reach[k % count] * 0.97f));
				Vector3 aside = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle));
				aside = reach == null ? right * aside.x + up * aside.y : toHere.MultiplyVector(aside);
				aside = (aside - way * Vector3.Dot(aside, way)).normalized;
				Vector3 near = at + aside * baseOpening - way * 0.003f, rimAt = at + aside * far - way * 0.003f;
				float u = 0.015f + 0.1f * Mathf.PingPong(k / 6f, 1);
				foreach (Vector3 point in new[] { near, rimAt, rimAt, rimAt - way * back }) points.Add(point);
				foreach (Vector3 normal in new[] { -way, -way, -aside, -aside }) normals.Add(normal);
				foreach (float v in new[] { 0.42f, 0.58f, 0.42f, 0.58f }) uv.Add(new Vector2(u, v));
			}
			for (int k = 0; k < count; ++k)
			{
				int a = 4 * k, b = a + 4;
				Face(points, normals, triangles, a, a + 1, b, b + 1);
				if (back > 0) Face(points, normals, triangles, a + 2, a + 3, b + 2, b + 3);
			}
			collar.SetVertices(points);
			collar.SetNormals(normals);
			collar.SetUVs(0, uv);
			collar.SetTriangles(triangles, 0);
			collar.RecalculateBounds();
			rim.sharedMesh = collar;
		}

		// How far the frame of a hatch reaches from the middle of the tunnel. It doesn't have to be any wider than that, and on the side
		// of a round cabin it would stick out into the open.
		float WidestOf(FreeIvaHatch hatch, Vector3 at, Vector3 way)
		{
			const float unknown = 0.85f;
			if (!hatch.internalProp.hasModel) return unknown;
			Transform door = Doorway.DoorOf(hatch);
			float most = 0;
			foreach (MeshFilter filter in hatch.internalProp.GetComponentsInChildren<MeshFilter>(true))
			{
				if (filter.sharedMesh == null || (door != null && filter.transform.IsChildOf(door)) || (hatch.tubeTransform != null && filter.transform.IsChildOf(hatch.tubeTransform))) continue;
				Bounds box = filter.sharedMesh.bounds;
				for (int i = 0; i < 8; ++i)
				{
					Vector3 corner = box.center + Vector3.Scale(box.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
					Vector3 from = internalModel.transform.InverseTransformPoint(filter.transform.TransformPoint(corner)) - at;
					most = Mathf.Max(most, (from - way * Vector3.Dot(from, way)).magnitude);
				}
			}
			return most < 0.2f || most > 1.5f ? unknown : most + 0.04f;
		}

		// Two triangles, turned to the side their normals are on
		static void Face(List<Vector3> points, List<Vector3> normals, List<int> triangles, int a, int b, int c, int d)
		{
			bool isRight = Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), normals[a]) > 0;
			triangles.AddRange(isRight ? new[] { a, b, c, c, b, d } : new[] { a, c, b, c, d, b });
		}

		Vector3 Base { get { AttachNode bottom = part.FindAttachNode("bottom"); return Quaternion.Inverse(turn) * (bottom != null ? bottom.position : Vector3.zero); } }

		// ---- drawing it ----

		void Draw(Vector3 tipAt, Vector3 tipWay)
		{
			Vector3 from = Base, way = Quaternion.Inverse(turn) * Vector3.up;
			Vector3 to = tipAt - tipWay * inset;
			List<Arc> path = Path(from, way, to, tipWay);
			if (skin == null) Make(path);

			// the hatch at the end goes along. Its own tunnel leaves it downwards.
			Transform hatch = end.internalProp.transform;
			hatch.localPosition = to;
			if (start != null) start.internalProp.transform.localPosition = from;
			hatch.localRotation = Quaternion.FromToRotation(Vector3.back, tipWay) * Quaternion.Euler(90, 0, 0);

			List<Ring> rings = Rings(path, folds * RingsPerFold), plain = Rings(path, Mathf.Max(12, folds));
			DrawSkin(rings);
			DrawSolid(plain);

			for (int i = 0; i < grips.Count; ++i)
			{
				Ring a = plain[plain.Count * i / (grips.Count + 1)], b = plain[Mathf.Min(plain.Count - 1, plain.Count * (i + 1) / (grips.Count + 1) + 1)];
				Vector3 step = b.At - a.At;
				Transform grip = grips[i].transform;
				grip.localPosition = (a.At + b.At) * 0.5f;
				grip.localRotation = Quaternion.LookRotation(step, a.Up);
				grips[i].size = new Vector3(0.3f, 0.3f, step.magnitude + 0.05f);
			}
			lamp.transform.localPosition = plain[plain.Count / 2].At;
			lamp.range = Mathf.Max(1.2f, rings[rings.Count - 1].Far * 0.9f);

			// FreeIva goes by this to tell which cabin someone is in
			InternalModuleFreeIva module = InternalModuleFreeIva.GetForModel(internalModel);
			if (module != null) module.ShellColliderBounds = solid.bounds;
		}

		void Make(List<Arc> path)
		{
			float longest = Mathf.Max(radius * 4, 0); // as many folds as it takes when it's out; pushed in they just come closer together
			foreach (Arc arc in path) longest = Mathf.Max(longest, arc.Length * 2);
			folds = Mathf.Clamp(Mathf.RoundToInt(longest / Fold), 12, 48);

			skin = new Mesh { name = "flexible tunnel" };
			solid = new Mesh { name = "flexible tunnel walls" };
			skin.MarkDynamic();
			solid.MarkDynamic();
			GameObject look = new GameObject("FreeBuildIVA flexible tunnel") { layer = Visible };
			look.transform.SetParent(internalModel.transform, false);
			look.AddComponent<MeshFilter>().sharedMesh = skin;
			MeshRenderer renderer = look.AddComponent<MeshRenderer>();
			Texture2D picture = GameDatabase.Instance.GetTexture(texture, false), shine = GameDatabase.Instance.GetTexture(glow, false);
			material = new Material(Shader.Find(shine != null ? "KSP/Emissive/Diffuse" : "KSP/Diffuse")) { mainTexture = picture };
			if (shine != null)
			{
				material.SetTexture("_Emissive", shine);
				material.SetColor("_EmissiveColor", Color.white);
			}
			renderer.sharedMaterial = material;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided; // or the sun shines in

			GameObject walls = new GameObject("FreeBuildIVA flexible tunnel walls") { layer = Kerbals };
			walls.transform.SetParent(internalModel.transform, false);
			wall = walls.AddComponent<MeshCollider>();

			GameObject light = new GameObject("FreeBuildIVA flexible tunnel light") { layer = Visible };
			light.transform.SetParent(internalModel.transform, false);
			lamp = light.AddComponent<Light>();
			lamp.type = LightType.Point;
			lamp.color = new Color(1, 0.95f, 0.87f);
			lamp.intensity = 0.55f;
			lamp.cullingMask = 1 << Visible | 1 << Kerbals;

			MakeGrips();
		}

		// Something to hold on to all the way, for when it stands upright. The end hatch has a handrail, these work the same one.
		void MakeGrips()
		{
			InternalModule rail = null;
			foreach (InternalModule module in end.internalProp.GetComponentsInChildren<InternalModule>(true)) if (module.GetType().Name == "HandRail") rail = module;
			MethodInfo click = rail == null ? null : rail.GetType().GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
			if (click == null) return;
			Action hold = (Action)Delegate.CreateDelegate(typeof(Action), rail, click);
			for (int i = 0; i < Grips; ++i)
			{
				GameObject grip = new GameObject("FreeBuildIVA flexible tunnel grip") { layer = Kerbals, tag = "Ladder" };
				grip.transform.SetParent(internalModel.transform, false);
				BoxCollider box = grip.AddComponent<BoxCollider>();
				box.isTrigger = true;
				grip.AddComponent<ClickWatcher>().AddMouseDownAction(hold);
				grips.Add(box);
			}
		}

		void DrawSkin(List<Ring> rings)
		{
			List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
			List<Vector2> uv = new List<Vector2>();
			List<int> triangles = new List<int>();
			float length = Mathf.Max(0.01f, rings[rings.Count - 1].Far), steep = Mathf.Min(1.2f, Mathf.PI * Deep * folds / length);
			for (int i = 0; i < rings.Count; ++i)
			{
				Ring ring = rings[i];
				float phase = 2 * Mathf.PI * i / RingsPerFold, r = ring.Radius - Deep * 0.5f * (1 - Mathf.Cos(phase)), lean = -Mathf.Sin(phase) * steep;
				for (int k = 0; k <= Sides; ++k)
				{
					float angle = 2 * Mathf.PI * k / Sides;
					Vector3 outward = ring.Right * Mathf.Cos(angle) + ring.Up * Mathf.Sin(angle);
					points.Add(ring.At + outward * r);
					normals.Add((-outward + ring.Way * lean).normalized);
					uv.Add(new Vector2(k / (float)Sides, i / (float)RingsPerFold));
				}
			}
			Tube(triangles, rings.Count, Sides + 1, false);
			Lip(points, normals, uv, triangles, rings[0], baseOpening, 1);
			Lip(points, normals, uv, triangles, rings[rings.Count - 1], endOpening, -1);
			skin.Clear();
			skin.SetVertices(points);
			skin.SetNormals(normals);
			skin.SetUVs(0, uv);
			skin.SetTriangles(triangles, 0);
			skin.RecalculateBounds();
		}

		void DrawSolid(List<Ring> rings)
		{
			List<Vector3> points = new List<Vector3>();
			List<int> triangles = new List<int>();
			foreach (Ring ring in rings)
			{
				for (int k = 0; k < SolidSides; ++k)
				{
					float angle = 2 * Mathf.PI * k / SolidSides;
					points.Add(ring.At + (ring.Right * Mathf.Cos(angle) + ring.Up * Mathf.Sin(angle)) * (ring.Radius - Deep * 0.5f));
				}
			}
			Tube(triangles, rings.Count, SolidSides, true);
			Lip(points, null, null, triangles, rings[0], baseOpening, 1);
			Lip(points, null, null, triangles, rings[rings.Count - 1], endOpening, -1);
			solid.Clear();
			solid.SetVertices(points);
			solid.SetTriangles(triangles, 0);
			solid.RecalculateBounds();
			wall.sharedMesh = null;
			wall.sharedMesh = solid;
		}

		// The sides of it, facing inwards
		static void Tube(List<int> triangles, int rings, int around, bool isClosed)
		{
			for (int i = 0; i + 1 < rings; ++i)
			{
				for (int k = 0; k < (isClosed ? around : around - 1); ++k)
				{
					int a = i * around + k, b = i * around + (k + 1) % around, c = a + around, d = b + around;
					triangles.AddRange(new[] { a, c, b, b, c, d });
				}
			}
		}

		// Where the hatch is narrower than the tunnel: a flat ring that closes the rest. "inward" is which way along the tunnel it faces.
		void Lip(List<Vector3> points, List<Vector3> normals, List<Vector2> uv, List<int> triangles, Ring ring, float opening, int inward)
		{
			if (opening >= ring.Radius - Deep) return;
			int first = points.Count;
			for (int k = 0; k <= Sides; ++k)
			{
				float angle = 2 * Mathf.PI * k / Sides;
				Vector3 outward = ring.Right * Mathf.Cos(angle) + ring.Up * Mathf.Sin(angle);
				points.Add(ring.At + outward * opening);
				points.Add(ring.At + outward * (ring.Radius + 0.02f));
				if (normals == null) continue;
				normals.Add(ring.Way * inward);
				normals.Add(ring.Way * inward);
				uv.Add(new Vector2(0.03f, 0.3f));
				uv.Add(new Vector2(0.06f, 0.5f));
			}
			for (int k = 0; k < Sides; ++k)
			{
				int a = first + 2 * k, b = a + 1, c = a + 2, d = a + 3;
				triangles.AddRange(inward > 0 ? new[] { a, b, c, c, b, d } : new[] { a, c, b, c, d, b });
			}
		}
	}
}
