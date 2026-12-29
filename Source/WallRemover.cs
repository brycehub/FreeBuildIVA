// FreeBuildIVA: takes out the walls between joined interiors, and puts them back when the parts separate.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using FreeIva;
using UnityEngine;
using UnityEngine.Rendering;

namespace FreeBuildIVA
{
	partial class WallRemover
	{
		const int KerbalLayer = 16; // what kerbals bump into
		const int InteriorLayer = 20;
		const string LiningName = "FreeBuildIVA lining";
		const float SmallestEdge = 0.05f;
		const float SmallestOpening = 0.5f; // square metres
		const float SimilarSize = 0.38f; // how much of the bigger cabin the opening has to cover. Below that it'd just be a hole in a wall,
		const float WholeRoom = 1.2f; // unless it's this big and takes in nearly all of the smaller cabin
		const float WallMounted = 0.12f; // props that stick out less than this were only there because of the wall
		const float InTheWay = 0.2f; // and so were bigger ones, if they're this far from any edge of the opening

		readonly Dictionary<InternalModel, Interior> interiors = new Dictionary<InternalModel, Interior>();
		readonly List<Joint> joints = new List<Joint>();

		// Two hatches that lead to each other, and the opening made between them
		class Joint
		{
			public Side A, B;
			public Opening Opening; // null if this wall has to stay
			public string Problem; // and why
		}

		class Side
		{
			public FreeIvaHatch Hatch;
			public Interior Interior;
			public EndView View;
			public Opening Region; // what gets cut out here, if that's more than the opening
			public Matrix4x4 InteriorToJoint;
			public bool IsDoorway; // the wall stays, apart from a doorway (see Portal.cs)
			public float DoorFrom; // and that gets cut out from this depth on
			public bool IsTightDoor; // with things standing right behind it
			public GameObject Lining;
			public readonly List<GameObject> HiddenHatch = new List<GameObject>();
		}

		// Everything changed in one interior, so it can be put back exactly
		class Interior
		{
			public InternalModel Model;
			public bool NeedsRecut;
			public readonly Dictionary<MeshFilter, Mesh> Originals = new Dictionary<MeshFilter, Mesh>();
			public readonly List<Collider> DisabledColliders = new List<Collider>();
			public readonly List<GameObject> AddedColliders = new List<GameObject>();
			public readonly List<Mesh> AddedMeshes = new List<Mesh>();
		}

		// A copy of one mesh that the background thread can work on
		class Piece
		{
			public MeshFilter Filter; // set for something you see
			public Collider Collider; // set for something you bump into
			public Material[] Materials;
			public Matrix4x4 ToJoint;
			public bool IsVisible, IsMirrored;
			public bool IsProp { get { return Prop != null; } }
			public bool IsHatch; // only shows where the hatch is, never cut
			public bool GoesThrough; // a ladder or a rail that went through the hatch: a doorway leaves it as it is
			public Prop Prop; // the object this belongs to, or null if it's part of the cabin itself
			public Picture[] Pictures; // small copies of the textures, by material
			public Vector3[] Vertices, Normals;
			public Vector4[] Tangents;
			public Vector2[] UV, UV2;
			public Color32[] Colors;
			public int[][] Triangles;
			public bool[] CanCopyLook; // for each material: solid enough to use on the lining
			public bool[] HasLight; // for each material: whether its lighting is painted on
			public Vector3[] Points, JointNormals; // vertices in joint space
			public MeshCut Cut;
			public List<int>[] NewTriangles;
		}

		// One loose object, such as a bag or a rack, which can be made of several pieces
		class Prop
		{
			public Vector3 Low = Vector3.one * float.MaxValue, High = Vector3.one * float.MinValue;
			public bool IsRemoved, IsHatch, IsSeat;

			// Racks, lockers and seats stay where they are and a doorway has to keep clear of them. Bags, boxes and lamps just go.
			public bool IsFurniture
			{
				get
				{
					Vector3 size = High - Low;
					return IsSeat || Math.Max(size.x, Math.Max(size.y, size.z)) > 0.75f || size.x * size.y * size.z > 0.12f;
				}
			}
		}

		// ---- keeping track ----

		// Runs for the whole flight, doing one joint at a time. isOpen says whether a hatch currently has its door removed.
		public IEnumerator Run(Func<IEnumerable<FreeIvaHatch>> openHatches, Func<FreeIvaHatch, bool> isOpen, Func<FreeIvaHatch, bool> keepsWall, Func<bool> insideVessel)
		{
			while (true)
			{
				yield return null;
				if (!insideVessel()) { IsBusy = false; continue; }

				ForgetUnloaded();
				CloseSeparated(hatch => isOpen(hatch) && !keepsWall(hatch));

				Interior changed = FindChanged();
				FreeIvaHatch next = changed != null ? null : FindNewJoint(openHatches(), isOpen, keepsWall);
				IsBusy = changed != null || next != null;
				if (!IsBusy) continue;

				IEnumerator work = changed != null ? Recut(changed) : OpenJoint(next, next.ConnectedHatch);
				while (Advance(work)) yield return null;
			}
		}

		// One bad interior shouldn't stop the rest from working
		static bool Advance(IEnumerator work)
		{
			try
			{
				return work.MoveNext();
			}
			catch (Exception e)
			{
				OpenDoorways.Log("problem while removing a wall: " + e);
				return false;
			}
		}

		public static bool IsBusy, Debugging; // for testing
		public static string DebugText = "";

		// For testing: a line to draw on a picture of the join, seen along it. "layer" says what it belongs to.
		internal static void Sketch(string layer, float x0, float y0, float x1, float y1)
		{
			if (Debugging) DebugText += "@ " + layer + " " + x0.ToString("0.0000") + " " + y0.ToString("0.0000") + " " + x1.ToString("0.0000") + " " + y1.ToString("0.0000") + "\n";
		}

		internal static void Sketch(string layer, IEnumerable<Segment> lines)
		{
			if (!Debugging) return;
			System.Text.StringBuilder text = new System.Text.StringBuilder();
			foreach (Segment s in lines) text.Append("@ ").Append(layer).Append(s.Look < 0 ? "?" : "").Append(' ').Append(s.X0.ToString("0.0000")).Append(' ').Append(s.Y0.ToString("0.0000")).Append(' ').Append(s.X1.ToString("0.0000")).Append(' ').Append(s.Y1.ToString("0.0000")).Append('\n');
			DebugText += text.ToString();
		}

		// Why a wall that was meant to go is still there; null if it's gone, or not tried yet
		public string ProblemAt(FreeIvaHatch hatch)
		{
			foreach (Joint joint in joints) if (joint.A.Hatch == hatch || joint.B.Hatch == hatch) return joint.Problem;
			return null;
		}

		void ForgetUnloaded()
		{
			List<InternalModel> gone = null;
			foreach (KeyValuePair<InternalModel, Interior> pair in interiors)
			{
				if (pair.Key != null) continue;
				foreach (Mesh mesh in pair.Value.AddedMeshes) UnityEngine.Object.Destroy(mesh);
				if (gone == null) gone = new List<InternalModel>();
				gone.Add(pair.Key);
			}
			if (gone == null) return;
			foreach (InternalModel model in gone) interiors.Remove(model);
		}

		void CloseSeparated(Func<FreeIvaHatch, bool> isOpen)
		{
			for (int i = joints.Count - 1; i >= 0; --i)
			{
				Joint joint = joints[i];
				if (IsJoined(joint.A, joint.B, isOpen) && IsJoined(joint.B, joint.A, isOpen))
				{
					if (joint.Opening == null) continue; // a wall that stays keeps its frame too
					KeepHatchHidden(joint.A);
					KeepHatchHidden(joint.B);
					continue;
				}

				joints.RemoveAt(i);
				if (joint.Opening == null) continue;
				CloseSide(joint.A);
				CloseSide(joint.B);
			}
		}

		static bool IsJoined(Side side, Side other, Func<FreeIvaHatch, bool> isOpen)
		{
			return side.Hatch != null && other.Hatch != null && side.Hatch.ConnectedHatch == other.Hatch && isOpen(side.Hatch);
		}

		// FreeIva turns the tunnel back on whenever it rechecks its connections
		static void KeepHatchHidden(Side side)
		{
			HideHatch(side);
		}

		static void CloseSide(Side side)
		{
			if (side.Lining != null) UnityEngine.Object.Destroy(side.Lining);
			foreach (GameObject piece in side.HiddenHatch)
			{
				if (piece != null) piece.SetActive(true);
			}
			side.HiddenHatch.Clear();
			side.Interior.NeedsRecut = true;
		}

		Interior FindChanged()
		{
			foreach (Interior interior in interiors.Values)
			{
				if (interior.NeedsRecut) return interior;
			}
			return null;
		}

		FreeIvaHatch FindNewJoint(IEnumerable<FreeIvaHatch> openHatches, Func<FreeIvaHatch, bool> isOpen, Func<FreeIvaHatch, bool> keepsWall)
		{
			foreach (FreeIvaHatch hatch in openHatches)
			{
				if (hatch == null) continue;
				FreeIvaHatch other = hatch.ConnectedHatch;
				if (other == null || other.ConnectedHatch != hatch || !isOpen(other) || keepsWall(hatch) || keepsWall(other)) continue;

				bool known = false;
				foreach (Joint joint in joints)
				{
					if (joint.A.Hatch == hatch || joint.B.Hatch == hatch) { known = true; break; }
				}
				if (!known) return hatch;
			}
			return null;
		}

		// ---- opening one joint ----

		IEnumerator OpenJoint(FreeIvaHatch hatchA, FreeIvaHatch hatchB)
		{
			string name = OpenDoorways.Describe(hatchA) + " and " + OpenDoorways.Describe(hatchB);
			Joint joint = new Joint { A = new Side { Hatch = hatchA }, B = new Side { Hatch = hatchB } };
			joints.Add(joint); // even if it fails, so it isn't tried again every frame

			Vector3 axis;
			string problem = CheckJoint(hatchA, hatchB, out axis);
			if (problem != null)
			{
				joint.Problem = problem;
				OpenDoorways.Log("wall kept between " + name + ": " + problem);
				yield break;
			}

			Vector3 a = hatchA.transform.position, b = hatchB.transform.position;
			Vector3 up = Math.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
			Matrix4x4 worldToJoint = Matrix4x4.TRS((a + b) * 0.5f, Quaternion.LookRotation(axis, up), Vector3.one).inverse;
			float hatchDepth = -0.5f * Vector3.Dot(b - a, axis);

			Prepare(joint.A, 1, hatchDepth, worldToJoint);
			Prepare(joint.B, -1, hatchDepth, worldToJoint);
			List<Piece> piecesA = Collect(joint.A), piecesB = Collect(joint.B);

			if (Debugging) foreach (List<Piece> list in new[] { piecesA, piecesB }) for (int i = 0; i < list.Count; ++i) if (list[i].Filter != null && list[i].IsVisible && list[i].Prop == null) DebugText += "piece " + i * 64 + " " + list[i].Filter.name + " copy " + list[i].CanCopyLook[0] + " " + list[i].Materials[0].shader.name + "\n";

			Vector3 wayUpA = UpAt(joint.A, worldToJoint), wayUpB = UpAt(joint.B, worldToJoint);
			Vector2 upA = Flat(wayUpA), upB = Flat(wayUpB), upright = upA != Vector2.zero ? upA : upB;
			bool isLevel = upA == Vector2.zero || upB == Vector2.zero || Vector2.Dot(upA, upB) > 0.98f;
			// (a cabin without seats only says up is its own y, which is a guess)
			bool hasUpA = hatchA.internalModel.seats.Count > 0, hasUpB = hatchB.internalModel.seats.Count > 0;
			Vector2 knownUpA = hasUpA ? upA : Vector2.zero, knownUpB = hasUpB ? upB : Vector2.zero;
			bool isAcross = (hasUpA && Math.Abs(wayUpA.z) > 0.7f) || (hasUpB && Math.Abs(wayUpB.z) > 0.7f); // the join goes through a floor or a ceiling
			DoorShape door = null;

			Opening opening = null;
			Lining[] linings = null;
			string reason = null, details = null;
			Task task = new Task(() =>
			{
				EndView a1 = joint.A.View, b1 = joint.B.View;
				Look(a1, piecesA);
				Look(b1, piecesB);
				if (!a1.FindWall() || !b1.FindWall()) { reason = "couldn't find a wall there"; return; }
				if (a1.IsCrowded || b1.IsCrowded) { reason = "there are other hatches all around it"; return; }

				if (a1.IsChamber) FindCleanSlice(0, a1, piecesA); else FindClosedSlice(0, a1, piecesA);
				if (b1.IsChamber) FindCleanSlice(1, b1, piecesB); else FindClosedSlice(1, b1, piecesB);
				List<Back> backsA, backsB;
				List<Segment> outlineA = Outline(0, a1, piecesA, out backsA), outlineB = Outline(1, b1, piecesB, out backsB);
				Slicer.Snap(outlineB, outlineA);
				Sketch("A", outlineA);
				Sketch("B", outlineB);
				Opening found = Opening.Find(outlineA, outlineB, a1.IsChamber, b1.IsChamber);
				if (found == null)
				{
					// A doorway doesn't need the shape the two have in common, only room on both sides
					if (a1.IsChamber || b1.IsChamber) { reason = "couldn't work out the shape"; return; }
					Opening shape;
					string made;
					linings = MakeDoorway(a1, b1, piecesA, piecesB, outlineA, outlineB, knownUpA, knownUpB, isAcross, 0, out shape, out door, out made);
					if (linings == null) { door = null; reason = made; details = "no shape in common"; return; }
					shape.ForgetDetails();
					reason = "no shape in common, cut at " + a1.SliceDepth.ToString("0.00") + " and " + b1.SliceDepth.ToString("0.00") + ", walls at " + a1.WallDepth.ToString("0.00") + " and " + b1.WallDepth.ToString("0.00") + ", " + made;
					opening = shape;
					return;
				}
				string sizes = found.Area.ToString("0.0") + " shared, " + found.AreaA.ToString("0.0") + " and " + found.AreaB.ToString("0.0") + " square metres";
				bool similar = found.Area > Math.Max(found.AreaA, found.AreaB) * SimilarSize;
				bool wholeRoom = found.Area > WholeRoom && found.Area > Math.Min(found.AreaA, found.AreaB) * 0.75f;
				bool isChamber = found.IsCompartment || a1.IsChamber || b1.IsChamber, wholeChamber = isChamber && found.Area > Math.Min(found.AreaA, found.AreaB) * 0.85f;
				sizes += (found.IsCompartment ? ", only its chamber" : "") + ", cut at " + a1.SliceDepth.ToString("0.00") + " and " + b1.SliceDepth.ToString("0.00") + ", walls at " + a1.WallDepth.ToString("0.00") + " and " + b1.WallDepth.ToString("0.00");
				bool fits = found.Area >= SmallestOpening && (similar || wholeRoom || wholeChamber);
				if (Debugging) foreach (Opening.Edge e in found.Edges) Sketch(e.SolidA && e.SolidB ? "both" : e.SolidA ? "onlyA" : "onlyB", e.X0, e.Y0, e.X1, e.Y1);

				// The whole wall only goes between cabins of the same shape. Anywhere else the edges would follow every beam and
				// shelf of both, so those get a doorway.
				if (!isChamber && !(fits && !isAcross && IsAlike(found)))
				{
					Opening shape;
					string made;
					linings = MakeDoorway(a1, b1, piecesA, piecesB, outlineA, outlineB, knownUpA, knownUpB, isAcross, found.AreaA < found.AreaB ? 0 : 1, out shape, out door, out made);
					if (linings == null) { door = null; reason = made; details = sizes; return; } // (the builder shows the reason to the player)
					found.ForgetDetails();
					shape.ForgetDetails();
					reason = sizes + ", " + made;
					opening = shape;
					return;
				}
				if (!fits)
				{
					reason = "the two sides are too different (" + sizes + ")";
					return;
				}
				if (Debugging) foreach (Opening.Edge e in found.Edges) DebugText += string.Format("{0:0.000},{1:0.000} {2:0.000},{3:0.000} {4}{5} ", e.X0, e.Y0, e.X1, e.Y1, e.SolidA ? "A" : "-", e.SolidB ? "B" : "-") + (e.A != null ? "a" : "") + (e.B != null ? "b" : "") + "\n";
				if (Debugging && found.IsCompartment)
				{
					for (int side = 0; side < 2; ++side)
					{
						EndView view = side == 0 ? a1 : b1;
						DebugText += "side " + side + " slice " + view.SliceDepth.ToString("0.000") + " wall " + view.WallDepth.ToString("0.000") + " hatch " + view.HatchExtent() + "\n";
						foreach (Segment line in found.Rims[side]) DebugText += string.Format("rim {0:0.000},{1:0.000} {2:0.000},{3:0.000} faces {4:0.0},{5:0.0} look {6} near {7}{8}\n", line.X0, line.Y0, line.X1, line.Y1, line.FaceX, line.FaceY, line.Look, view.IsNearHatch(line.X0, line.Y0), view.IsNearHatch((line.X0 + line.X1) / 2, (line.Y0 + line.Y1) / 2));
					}
				}
				sizes += ", plain " + found.Plainness.ToString("0.00");
				Taper taper = a1.IsChamber || b1.IsChamber ? null : Taper.Find(found, outlineA, outlineB);
				if (taper != null)
				{
					// more room makes for a gentler slope
					StepBack(0, a1, piecesA, taper.Shapes[0]);
					StepBack(1, b1, piecesB, taper.Shapes[1]);
					List<Segment> longA = LongOutline(0, a1, piecesA, ref backsA), longB = LongOutline(1, b1, piecesB, ref backsB);
					Opening longer = Opening.Find(longA, longB);
					Taper gentle = longer == null ? null : Taper.Find(longer, longA, longB);
					if (gentle != null) { taper = gentle; found = longer; outlineA = longA; outlineB = longB; }
					else
					{
						a1.StepBack(0);
						b1.StepBack(0);
						outlineA = Outline(0, a1, piecesA, out backsA);
						outlineB = Outline(1, b1, piecesB, out backsB);
					}
					sizes += ", tapered from " + a1.SliceDepth.ToString("0.00") + " to " + b1.SliceDepth.ToString("0.00");
					linings = Lining.Make(taper, a1, b1, outlineA, outlineB, line => PictureOf(line.Look, line.Side == 0 ? piecesA : piecesB));
					joint.A.Region = taper.Shapes[0];
					joint.B.Region = taper.Shapes[1];
					CutAll(piecesA, found, a1, outlineA, joint.A.Region);
					CutAll(piecesB, found, b1, outlineB, joint.B.Region);
					AddBacks(linings[0], a1, piecesA, backsA, found);
					AddBacks(linings[1], b1, piecesB, backsB, found);
					if (isLevel) sizes += Bridge(linings, piecesA, piecesB, a1, b1, found, upright);
					found.ForgetDetails();
					foreach (Opening shape in taper.Shapes) shape.ForgetDetails();
					reason = sizes;
					opening = found;
					return;
				}
				EndPiece endA = a1.IsChamber && found.IsCompartment ? TakeEnd(a1, piecesA, found) : null, endB = b1.IsChamber && found.IsCompartment ? TakeEnd(b1, piecesB, found) : null;
				if (endA != null || endB != null) sizes += ", with its own end";
				linings = Lining.Make(found, a1, b1, outlineA, outlineB, endA, endB);
				CutAll(piecesA, found, a1, outlineA);
				CutAll(piecesB, found, b1, outlineB);
				AddBacks(linings[0], a1, piecesA, backsA, found);
				AddBacks(linings[1], b1, piecesB, backsB, found);
				if (isLevel) sizes += Bridge(linings, piecesA, piecesB, a1, b1, found, upright);
				found.ForgetDetails();
				reason = sizes;
				opening = found;
			});
			while (!task.Done) yield return null;

			if (opening == null)
			{
				joint.Problem = task.Error != null ? "something went wrong" : reason;
				OpenDoorways.Log("wall kept between " + name + ": " + (task.Error ?? reason + (details == null ? "" : " (" + details + ")")));
				yield break;
			}
			if (hatchA == null || hatchB == null) yield break; // unloaded while we were working

			joint.Opening = opening;
			joint.A.IsDoorway = joint.B.IsDoorway = door != null;
			if (door != null)
			{
				joint.A.DoorFrom = door.CutFrom[0];
				joint.B.DoorFrom = door.CutFrom[1];
				joint.A.IsTightDoor = joint.B.IsTightDoor = door.IsTight;
			}
			Apply(joint.A, piecesA);
			Apply(joint.B, piecesB);
			AddLining(joint.A, linings[0], piecesA);
			AddLining(joint.B, linings[1], piecesB);
			HideHatch(joint.A);
			HideHatch(joint.B);
			joint.A.View.ForgetDetails();
			joint.B.View.ForgetDetails();
			OpenDoorways.Log("wall removed between " + name + ": " + reason);
		}

		// Puts an interior back to normal, then cuts it again for the joints it still has
		IEnumerator Recut(Interior interior)
		{
			interior.NeedsRecut = false;
			Restore(interior);
			foreach (Joint joint in joints.ToArray())
			{
				if (joint.Opening == null) continue;
				Side side = joint.A.Interior == interior ? joint.A : joint.B.Interior == interior ? joint.B : null;
				if (side == null) continue;

				List<Piece> pieces = Collect(side);
				Task task = new Task(() =>
				{
					foreach (Piece piece in pieces) Place(piece);
					if (side.IsDoorway) { CutDoorway(side == joint.A ? 0 : 1, pieces, joint.Opening, side.View, side.DoorFrom, side.IsTightDoor); return; }
					List<Back> backs;
					CutAll(pieces, joint.Opening, side.View, Outline(0, side.View, pieces, out backs), side.Region);
				});
				while (!task.Done) yield return null;
				if (task.Error != null) OpenDoorways.Log("could not redo a wall: " + task.Error);
				else if (interior.Model != null) Apply(side, pieces);
			}
		}

		// The same shape, near enough: both walls go and each cabin's own surfaces carry on into the other
		static bool IsAlike(Opening shared) { return shared.Area > Math.Max(shared.AreaA, shared.AreaB) * SameShape; }

		const float SameShape = 0.88f; // how much of the bigger cabin's shape the two have to share to count as the same

		const float Furthest = 4.5f; // metres from hatch to hatch: enough for a long adapter between the two cabins

		static string CheckJoint(FreeIvaHatch a, FreeIvaHatch b, out Vector3 axis)
		{
			Vector3 between = b.transform.position - a.transform.position;
			Vector3 outA, outB;
			bool hasA = Outwards(a, out outA), hasB = Outwards(b, out outB);
			axis = hasA ? outA : hasB ? -outB : between.normalized;

			if (axis.sqrMagnitude < 0.5f) return "can't tell which way it faces";
			if (hasA && hasB && Vector3.Dot(outA, outB) > -0.95f) return "the hatches don't face each other";
			float along = Vector3.Dot(between, axis);
			if (along < -0.3f || along > Furthest) return "the hatches are " + along.ToString("0.0") + " m apart";
			if ((between - axis * along).magnitude > 0.5f) return "the hatches don't line up";
			if (Spins(a) || Spins(b)) return "one side spins";
			return null;
		}

		static bool Outwards(FreeIvaHatch hatch, out Vector3 direction)
		{
			direction = Vector3.zero;
			if (hatch.tubeTransform == null) return false;
			direction = hatch.tubeTransform.TransformDirection(Vector3.down);
			return true;
		}

		static bool Spins(FreeIvaHatch hatch)
		{
			InternalModuleFreeIva module = InternalModuleFreeIva.GetForModel(hatch.internalModel);
			return module != null && module.SecondaryInternalModel != null; // a centrifuge's core stands still, its ring doesn't
		}

		void Prepare(Side side, float outward, float hatchDepth, Matrix4x4 worldToJoint)
		{
			InternalModel model = side.Hatch.internalModel;
			if (!interiors.TryGetValue(model, out side.Interior))
			{
				side.Interior = new Interior { Model = model };
				interiors.Add(model, side.Interior);
			}
			side.View = new EndView(outward, hatchDepth);
			side.InteriorToJoint = worldToJoint * model.transform.localToWorldMatrix;

			// outside of flight, hatches haven't signed in with FreeIva yet
			InternalModuleFreeIva module = InternalModuleFreeIva.GetForModel(model);
			foreach (FreeIvaHatch other in module != null ? module.Hatches : new List<FreeIvaHatch>(model.GetComponentsInChildren<FreeIvaHatch>(true)))
			{
				if (other != null && other != side.Hatch && !IsWayOutside(other)) side.View.AddOtherHatch(worldToJoint.MultiplyPoint3x4(other.transform.position));
			}
		}

		// Exits for spacewalks aren't ports to other cabins, so they don't make a hub
		static bool IsWayOutside(FreeIvaHatch hatch)
		{
			string node = hatch.attachNodeId ?? "";
			return !string.IsNullOrEmpty(hatch.airlockName) && (node == "" || node.IndexOf("airlock", StringComparison.OrdinalIgnoreCase) >= 0);
		}

		// ---- reading the interior ----

		static List<Piece> Collect(Side side)
		{
			FreeIvaHatch hatch = side.Hatch;
			InternalModel model = side.Interior.Model;
			Matrix4x4 worldToJoint = side.InteriorToJoint * model.transform.worldToLocalMatrix;
			List<Piece> pieces = new List<Piece>();
			Dictionary<InternalProp, Prop> props = new Dictionary<InternalProp, Prop>();
			foreach (InternalSeat seat in model.seats)
			{
				if (seat != null && seat.internalProp != null && seat.internalProp.hasModel && !props.ContainsKey(seat.internalProp)) props.Add(seat.internalProp, new Prop { IsSeat = true });
			}

			foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
			{
				MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
				Mesh mesh = filter.sharedMesh;
				if (renderer == null || mesh == null || Ignored(filter.transform, hatch)) continue;

				Matrix4x4 toJoint = worldToJoint * filter.transform.localToWorldMatrix;
				if (!NearJoint(mesh.bounds, toJoint, side.View) || !mesh.isReadable) continue;

				Piece piece = Read(mesh, toJoint);
				piece.Filter = filter;
				piece.Materials = renderer.sharedMaterials;
				piece.Prop = PropOf(filter.transform, props);
				piece.CanCopyLook = Array.ConvertAll(piece.Materials, IsSolidLooking);
				piece.HasLight = Array.ConvertAll(piece.Materials, m => m != null && m.HasProperty("_LightMap") && m.GetTexture("_LightMap") != null);
				piece.Pictures = Array.ConvertAll(piece.Materials, m => IsSolidLooking(m) ? TextureReader.Read(m) : null);
				piece.IsVisible = renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly && !IsMask(piece.Materials);
				pieces.Add(piece);
			}

			if (hatch.internalProp.hasModel)
			{
				// including the door, which is switched off by now
				foreach (MeshFilter filter in hatch.GetComponentsInChildren<MeshFilter>(true))
				{
					Mesh mesh = filter.sharedMesh;
					if (mesh == null || !mesh.isReadable || (hatch.tubeTransform != null && filter.transform.IsChildOf(hatch.tubeTransform))) continue;
					Piece piece = Read(mesh, worldToJoint * filter.transform.localToWorldMatrix);
					piece.IsHatch = true;
					pieces.Add(piece);
				}
			}

			foreach (Collider collider in model.GetComponentsInChildren<Collider>())
			{
				if (!collider.enabled || collider.isTrigger || collider.gameObject.layer != KerbalLayer || Ignored(collider.transform, hatch)) continue;

				Mesh mesh = null;
				MeshCollider meshCollider = collider as MeshCollider;
				BoxCollider box = collider as BoxCollider;
				if (meshCollider != null) mesh = meshCollider.sharedMesh;
				if (mesh == null && box == null) continue;

				Matrix4x4 toJoint = worldToJoint * collider.transform.localToWorldMatrix;
				Bounds bounds = box != null ? new Bounds(box.center, box.size) : mesh.bounds;
				if (!NearJoint(bounds, toJoint, side.View) || (box == null && !mesh.isReadable)) continue;

				Piece piece = box != null ? ReadBox(box, toJoint) : Read(mesh, toJoint);
				piece.Collider = collider;
				piece.Prop = PropOf(collider.transform, props);
				pieces.Add(piece);
			}
			return pieces;
		}

		static bool Ignored(Transform transform, FreeIvaHatch hatch)
		{
			return IsPlacedByPlayer(transform) || (hatch.internalProp.hasModel && transform.IsChildOf(hatch.transform))
				|| transform.name == LiningName || (transform.parent != null && transform.parent.name == LiningName)
				|| transform.GetComponentInParent<Kerbal>() != null
				|| transform.GetComponentInParent<Rigidbody>() != null; // loose objects
		}

		// What the player put there with the builder stays exactly as it is
		static bool IsPlacedByPlayer(Transform transform)
		{
			for (Transform t = transform; t != null; t = t.parent)
			{
				if (t.GetComponent("PlacedTag") != null || t.name == "InteriorBuilder pick" || t.name == "InteriorBuilder hold" || t.name == "InteriorBuilder fixture") return true;
				if (t.GetComponent<InternalModel>() != null) return false;
			}
			return false;
		}

		// Modules placed straight in an interior also count as props, but without a model of their own
		static Prop PropOf(Transform transform, Dictionary<InternalProp, Prop> props)
		{
			InternalProp source = transform.GetComponentInParent<InternalProp>();
			if (source == null || !source.hasModel) return null;
			Prop prop;
			if (!props.TryGetValue(source, out prop)) props.Add(source, prop = new Prop { IsHatch = source.GetComponent<FreeIvaHatch>() != null });
			return prop;
		}

		// Invisible shapes that hide the outside world
		static bool IsMask(Material[] materials)
		{
			foreach (Material material in materials)
			{
				if (material != null && material.shader != null && material.shader.name.IndexOf("DepthMask", StringComparison.OrdinalIgnoreCase) < 0) return false;
			}
			return true;
		}

		// Not glass, and not missing
		static bool IsSolidLooking(Material material)
		{
			if (material == null || material.shader == null) return false;
			string name = material.shader.name;
			foreach (string word in new[] { "Alpha", "Trans", "Glass", "DepthMask", "Unlit", "Error" })
			{
				if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return false;
			}
			return true;
		}

		static bool NearJoint(Bounds bounds, Matrix4x4 toJoint, EndView view)
		{
			Vector3 low = Vector3.one * float.MaxValue, high = Vector3.one * float.MinValue;
			for (int i = 0; i < 8; ++i)
			{
				Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
				corner = toJoint.MultiplyPoint3x4(corner);
				corner.z *= view.Outward;
				low = Vector3.Min(low, corner);
				high = Vector3.Max(high, corner);
			}
			return high.z > view.DeepestVisible && low.x < Grid.Half && low.y < Grid.Half && high.x > -Grid.Half && high.y > -Grid.Half;
		}

		static Piece Read(Mesh mesh, Matrix4x4 toJoint)
		{
			Piece piece = new Piece
			{
				ToJoint = toJoint,
				IsMirrored = toJoint.determinant < 0,
				Vertices = mesh.vertices,
				Normals = mesh.normals,
				Tangents = mesh.tangents,
				UV = mesh.uv,
				UV2 = mesh.uv2,
				Colors = mesh.colors32,
				Triangles = new int[mesh.subMeshCount][]
			};
			for (int i = 0; i < piece.Triangles.Length; ++i) piece.Triangles[i] = mesh.GetTriangles(i);
			return piece;
		}

		static readonly int[] boxTriangles = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };

		static Piece ReadBox(BoxCollider box, Matrix4x4 toJoint)
		{
			Vector3[] corners = new Vector3[8];
			for (int i = 0; i < 8; ++i)
			{
				corners[i] = box.center + Vector3.Scale(box.size * 0.5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
			}
			return new Piece { ToJoint = toJoint, IsMirrored = toJoint.determinant < 0, Vertices = corners, Triangles = new[] { boxTriangles } };
		}

		// ---- background work: no Unity objects past this point, only plain numbers ----

		static void Look(EndView view, List<Piece> pieces)
		{
			for (int i = 0; i < pieces.Count; ++i)
			{
				Place(pieces[i]);
				if (pieces[i].IsHatch)
				{
					foreach (int[] triangles in pieces[i].Triangles) view.AddHatch(pieces[i].Points, triangles);
				}
				if (!pieces[i].IsVisible) continue;
				foreach (int[] triangles in pieces[i].Triangles) view.Add(pieces[i].Points, triangles, pieces[i].IsProp);
			}
		}

		// Everything that belongs to the cabin itself where the slice goes through
		static List<Segment> Outline(int side, EndView view, List<Piece> pieces, out List<Back> furniture)
		{
			List<Segment> outline = Slice(side, view, view.SliceDepth, pieces);
			Slicer.DropOuterSkins(outline);
			furniture = Slicer.TakeFurniture(outline);
			foreach (Back back in furniture) back.Depth = view.SliceDepth;
			Pattern.Continue(outline, view.SliceDepth, depth => Slice(side, view, depth, pieces), look =>
			{
				Picture[] pictures = pieces[look / 64].Pictures;
				return pictures != null && look % 64 < pictures.Length ? pictures[look % 64] : null;
			});
			return outline;
		}

		// Right by its door a chamber has trims and frames that would leave notches in the passage. A bit further in, its
		// shape is plain.
		static void FindCleanSlice(int side, EndView view, List<Piece> pieces)
		{
			const float Furthest = 0.42f, Step = 0.035f;
			float best = 0, first = view.SliceDepth, bestDepth = first;
			for (float back = 0; back <= Furthest; back += Step)
			{
				List<Segment> outline = Slice(side, view, first - back, pieces);
				Slicer.DropOuterSkins(outline);
				Slicer.TakeFurniture(outline);
				Opening alone = outline.Count == 0 ? null : Opening.FindAlone(outline, side);
				if (alone == null) continue;
				float plain = alone.Plainness;
				if (plain <= best + 0.004f) continue;
				best = plain;
				bestDepth = first - back;
				if (plain > 0.992f) break;
			}
			view.SliceAt(bestDepth);
		}

		// A wall that belongs to another space, above the ceiling for instance, can make the slice go in too far, right through
		// lockers and portholes. That leaves gaps in the outline and torn edges all over. If it's closed nearer to the wall,
		// and nothing would be left standing in the way, slice there instead.
		static void FindClosedSlice(int side, EndView view, List<Piece> pieces)
		{
			const float Step = 0.01f, FromWall = 0.015f;
			if (Slicer.IsClosedAround(PlainOutline(side, view, view.SliceDepth, pieces))) return;
			for (float depth = view.WallDepth - FromWall; depth > view.SliceDepth + Step; depth -= Step)
			{
				List<Segment> outline = PlainOutline(side, view, depth, pieces);
				if (!Slicer.IsClosedAround(outline)) continue;
				Opening alone = Opening.FindAlone(outline, side);
				if (alone == null || alone.Area < SmallestOpening || view.LeavesStanding(depth, alone)) continue;
				view.SliceAt(depth);
				return;
			}
		}

		// Goes back into the cabin for as long as it keeps the same shape
		static void StepBack(int side, EndView view, List<Piece> pieces, Opening shape)
		{
			const float Step = 0.03f, Most = 0.24f;
			float wall = view.SliceDepth, best = 0;
			for (float back = Step; back <= Most + 1e-4f; back += Step)
			{
				List<Segment> outline = PlainOutline(side, view, wall - back, pieces);
				if (!Slicer.IsClosedAround(outline)) break;
				Opening there = Opening.FindAlone(outline, side, true);
				if (there == null || !there.IsLike(shape)) break;
				best = back;
			}
			view.StepBack(best);
		}

		// The outline further back in the cabin, knowing how the surfaces really go on from there to the wall
		static List<Segment> LongOutline(int side, EndView view, List<Piece> pieces, ref List<Back> furniture)
		{
			float room = view.WallStart - view.SliceDepth;
			if (room < 0.02f) return Outline(side, view, pieces, out furniture);
			List<Segment> outline = Slice(side, view, view.SliceDepth, pieces), atWall = Slice(side, view, view.WallStart, pieces);
			Slicer.DropOuterSkins(outline);
			furniture = Slicer.TakeFurniture(outline);
			foreach (Back back in furniture) back.Depth = view.SliceDepth;
			foreach (Segment line in outline)
			{
				float x = (line.X0 + line.X1) * 0.5f, y = (line.Y0 + line.Y1) * 0.5f;
				Vector2 expected = (line.UV0 + line.UV1) * 0.5f - line.UVInwards * room;
				foreach (Segment there in atWall)
				{
					if (there.Look != line.Look || there.DistanceTo(x, y) > 0.008f || there.FaceX * line.FaceX + there.FaceY * line.FaceY < 0.95f) continue;
					float dx = there.X1 - there.X0, dy = there.Y1 - there.Y0, length = dx * dx + dy * dy;
					float t = length < 1e-9f ? 0 : ((x - there.X0) * dx + (y - there.Y0) * dy) / length;
					if ((there.UV0 + (there.UV1 - there.UV0) * t - expected).magnitude > 0.012f) continue;
					line.Onwards = room;
					break;
				}
			}
			return outline;
		}

		static Picture PictureOf(int look, List<Piece> pieces)
		{
			Picture[] pictures = look / 64 < pieces.Count ? pieces[look / 64].Pictures : null;
			return pictures != null && look % 64 < pictures.Length ? pictures[look % 64] : null;
		}

		static List<Segment> PlainOutline(int side, EndView view, float depth, List<Piece> pieces)
		{
			List<Segment> outline = Slice(side, view, depth, pieces);
			Slicer.DropOuterSkins(outline);
			Slicer.TakeFurniture(outline);
			return outline;
		}

		// Between where a chamber is sliced and the wall with the hatch there's still the end of its panels and trims
		static EndPiece TakeEnd(EndView view, List<Piece> pieces, Opening opening)
		{
			const float Shortest = 0.06f, NearWall = 0.04f;
			float from = view.SliceDepth, to = view.WallDepth, o = view.Outward;
			if (to - from < Shortest) return null;
			// some of it may stop just short of the wall, so go by where it's still all there
			EndPiece all = TakeEnd(view, pieces, opening, from, to, NearWall);
			List<Vector2> shape = null;
			float last = to - 0.003f;
			while (last > from + Shortest && !all.IsClosedAt(last, o, opening, out shape)) last -= 0.004f;
			bool isClosed = last > from + Shortest && all.IsClosedAt(from + 0.004f, o, opening, out shape) && all.IsClosedAt((from + last) / 2, o, opening, out shape) && all.IsClosedAt(last, o, opening, out shape);
			if (Debugging) DebugText += "end from " + from.ToString("0.000") + " to " + last.ToString("0.000") + " of " + to.ToString("0.000") + ", " + all.Points.Count + " points:" + all.Report + "\n";
			if (!isClosed) return null;
			EndPiece end = TakeEnd(view, pieces, opening, from, last, NearWall - (to - last));
			end.Mouth = shape;
			end.Depth = last;
			return end;
		}

		static EndPiece TakeEnd(EndView view, List<Piece> pieces, Opening opening, float from, float to, float nearWall)
		{
			float o = view.Outward;
			EndPiece end = new EndPiece();
			Vector3[] at = new Vector3[3], normals = new Vector3[3];
			Vector2[] uv = new Vector2[3], light = new Vector2[3];
			for (int i = 0; i < pieces.Count; ++i)
			{
				Piece piece = pieces[i];
				if (piece.IsHatch || piece.IsProp || !piece.IsVisible || !Has(piece.UV, piece)) continue;
				for (int s = 0; s < piece.Triangles.Length; ++s)
				{
					if (s >= piece.CanCopyLook.Length || !piece.CanCopyLook[s]) continue;
					int[] triangles = piece.Triangles[s];
					for (int t = 0; t + 2 < triangles.Length; t += 3)
					{
						float deepest = float.MaxValue, furthest = float.MinValue;
						for (int k = 0; k < 3; ++k)
						{
							at[k] = piece.Points[triangles[t + k]];
							uv[k] = piece.UV[triangles[t + k]];
							light[k] = Has(piece.UV2, piece) ? piece.UV2[triangles[t + k]] : Vector2.zero;
							deepest = Math.Min(deepest, at[k].z * o);
							furthest = Math.Max(furthest, at[k].z * o);
						}
						if (furthest <= from || deepest >= to) continue;
						Vector3 facing = Vector3.Cross(at[1] - at[0], at[2] - at[0]).normalized;
						// the wall itself, but not the trims just in front of it
						if (facing.z * o < -0.7f && deepest > to - nearWall) continue;
						Vector3 middle = (at[0] + at[1] + at[2]) * (1f / 3);
						float distance = opening.DistanceAt(middle.x, middle.y);
						if (distance > 0.02f || distance < -0.06f) continue; // boxes on the wall that's gone don't belong to it
						if (facing.x * facing.x + facing.y * facing.y > 0.1f && opening.DistanceAt(middle.x + facing.x * 0.03f, middle.y + facing.y * 0.03f) > distance + 0.006f) continue;
						for (int k = 0; k < 3; ++k) normals[k] = piece.JointNormals != null ? piece.JointNormals[triangles[t + k]] : facing;
						end.Add(i * 64 + s, o, from, to, at, normals, uv, light);
					}
				}
			}
			return end;
		}

		static List<Segment> Slice(int side, EndView view, float depth, List<Piece> pieces, bool withFurniture = false)
		{
			List<Segment> outline = new List<Segment>();
			for (int i = 0; i < pieces.Count; ++i)
			{
				Piece piece = pieces[i];
				if (withFurniture && piece.GoesThrough) continue;
				// (other hatches count as furniture too: without them the cabin's outline has a hole where each one is)
				if (piece.IsHatch || !piece.IsVisible || (piece.IsProp && !(withFurniture && (piece.Prop.IsFurniture || piece.Prop.IsHatch)))) continue;
				for (int s = 0; s < piece.Triangles.Length; ++s)
				{
					int look = s < piece.CanCopyLook.Length && piece.CanCopyLook[s] ? i * 64 + s : -1;
					Slicer.Add(outline, side, view.Outward, depth, look, piece.Points, piece.Triangles[s], piece.UV, piece.JointNormals, s < piece.HasLight.Length && piece.HasLight[s] && Has(piece.UV2, piece) ? piece.UV2 : null);
				}
			}
			return outline;
		}

		// Things that only made sense with a wall behind them go with it
		static void RemoveProps(List<Piece> pieces, Opening opening, EndView view, Opening region)
		{
			foreach (Piece piece in pieces)
			{
				Prop prop = piece.Prop;
				if (prop == null || prop.IsRemoved || prop.IsHatch) continue;
				float deepest = Math.Min(prop.Low.z * view.Outward, prop.High.z * view.Outward), furthest = Math.Max(prop.Low.z * view.Outward, prop.High.z * view.Outward);
				float inside = -opening.DistanceAt((prop.Low.x + prop.High.x) * 0.5f, (prop.Low.y + prop.High.y) * 0.5f), onWall = -region.DistanceAt((prop.Low.x + prop.High.x) * 0.5f, (prop.Low.y + prop.High.y) * 0.5f);
				bool wallMounted = deepest > view.WallStart - WallMounted && onWall > -0.04f;
				bool inTheWay = furthest > view.WallDepth - 0.1f && inside > InTheWay;
				prop.IsRemoved = wallMounted || inTheWay;
			}
		}

		// Racks and the like are usually only modelled from the front, and now you can see them from behind
		static void AddBacks(Lining lining, EndView view, List<Piece> pieces, List<Back> furniture, Opening opening)
		{
			foreach (Back back in furniture)
			{
				if (IsInside(back.Shape, opening)) lining.AddBack(back, view.Outward);
			}
			for (int i = 0; i < pieces.Count; ++i)
			{
				Piece piece = pieces[i];
				if (!piece.IsProp || piece.Prop.IsRemoved || piece.Prop.IsHatch || !piece.IsVisible || piece.CanCopyLook.Length == 0 || !piece.CanCopyLook[0] || piece.Points.Length == 0) continue; // (some displays have an empty shape until they're switched on)
				int end = 0;
				for (int n = 1; n < piece.Points.Length; ++n)
				{
					if (piece.Points[n].z * view.Outward > piece.Points[end].z * view.Outward) end = n;
				}
				float depth = piece.Points[end].z * view.Outward;
				if (depth < view.SliceDepth - 0.3f || Slicer.IsClosed(piece.Points, piece.Triangles)) continue;

				List<Vector2> corners = new List<Vector2>();
				foreach (Vector3 p in piece.Points) corners.Add(new Vector2(p.x, p.y));
				List<Vector2> shape = Slicer.Hull(corners);
				if (shape.Count < 3 || !IsInside(shape, opening)) continue;
				Vector2 light, usual = UsualColour(piece, out light);
				lining.AddBack(new Back { Shape = shape, Look = i * 64, Depth = depth, UV = usual, Light = light }, view.Outward);
			}
		}

		// Finds a spot on the texture that's typical of the whole thing, neither its darkest corner nor its brightest
		static Vector2 UsualColour(Piece piece, out Vector2 light)
		{
			light = Has(piece.UV2, piece) ? piece.UV2[0] : Vector2.zero;
			if (!Has(piece.UV, piece)) return Vector2.zero;
			Picture picture = piece.Pictures[0];
			if (picture == null) return piece.UV[0];
			List<KeyValuePair<float, int>> spots = new List<KeyValuePair<float, int>>();
			int[] triangles = piece.Triangles[0];
			for (int t = 0; t + 2 < triangles.Length; t += 3)
			{
				Vector3 c = picture.At(Center(piece.UV, triangles, t));
				spots.Add(new KeyValuePair<float, int>(c.x + c.y + c.z, t));
			}
			if (spots.Count == 0) return piece.UV[0];
			spots.Sort((a, b) => a.Key.CompareTo(b.Key));
			int usual = spots[spots.Count / 2].Value;
			if (Has(piece.UV2, piece)) light = Center(piece.UV2, triangles, usual);
			return Center(piece.UV, triangles, usual);
		}

		static Vector2 Center(Vector2[] uv, int[] triangles, int t) { return (uv[triangles[t]] + uv[triangles[t + 1]] + uv[triangles[t + 2]]) * (1f / 3); }

		static bool IsInside(List<Vector2> shape, Opening opening)
		{
			float x = 0, y = 0;
			foreach (Vector2 corner in shape) { x += corner.x; y += corner.y; }
			return opening.DistanceAt(x / shape.Count, y / shape.Count) < 0;
		}

		static void Place(Piece piece)
		{
			piece.Points = new Vector3[piece.Vertices.Length];
			for (int i = 0; i < piece.Points.Length; ++i)
			{
				Vector3 p = piece.Points[i] = piece.ToJoint.MultiplyPoint3x4(piece.Vertices[i]);
				if (piece.Prop == null) continue;
				piece.Prop.Low = Vector3.Min(piece.Prop.Low, p);
				piece.Prop.High = Vector3.Max(piece.Prop.High, p);
			}
			if (piece.IsVisible && Has(piece.Normals, piece))
			{
				piece.JointNormals = new Vector3[piece.Normals.Length];
				for (int i = 0; i < piece.Normals.Length; ++i) piece.JointNormals[i] = piece.ToJoint.MultiplyVector(piece.Normals[i]).normalized;
			}
			if (!piece.IsMirrored) return;

			// mirrored parts have their triangles facing the other way
			int[][] flipped = new int[piece.Triangles.Length][];
			for (int s = 0; s < flipped.Length; ++s) flipped[s] = Flip(piece.Triangles[s]);
			piece.Triangles = flipped;
		}

		static int[] Flip(IList<int> triangles)
		{
			int[] result = new int[triangles.Count];
			for (int i = 0; i + 2 < result.Length; i += 3)
			{
				result[i] = triangles[i];
				result[i + 1] = triangles[i + 2];
				result[i + 2] = triangles[i + 1];
			}
			return result;
		}

		static void CutAll(List<Piece> pieces, Opening opening, EndView view, List<Segment> outline, Opening region = null)
		{
			RemoveProps(pieces, opening, view, region ?? opening);
			CutPieces(pieces, region ?? opening, view.Outward, view.SliceDepth, region != null ? 0.03f : 0.0015f, outline);
		}

		// Takes everything inside a shape out of a cabin's end, from "depth" on, and whatever is within "margin" of that shape
		static void CutPieces(List<Piece> pieces, Opening opening, float outward, float depth, float margin, List<Segment> outline, float solidBack = 0.1f)
		{
			for (int i = 0; i < pieces.Count; ++i)
			{
				Piece piece = pieces[i];
				if (piece.IsHatch) continue;
				bool solid = piece.Collider != null;
				float from = piece.GoesThrough ? 1e6f : depth; // (nothing is that far out, so nothing of it gets cut)
				if (solid) piece.Cut = new MeshCut(opening, outward, from - solidBack, 0.05f, piece.Points, 0.1f);
				else piece.Cut = new MeshCut(opening, outward, from, margin, piece.Points, SmallestEdge);

				piece.NewTriangles = new List<int>[piece.Triangles.Length];
				for (int s = 0; s < piece.Triangles.Length; ++s)
				{
					if (piece.IsProp && (piece.Prop.IsRemoved || !solid)) { piece.NewTriangles[s] = new List<int>(); continue; } // all or nothing
					IList<int> triangles = piece.Triangles[s];
					if (!solid && outline != null && Has(piece.UV, piece))
					{
						int look = i * 64 + s;
						List<Segment> lines = outline.FindAll(line => line.Look == look && line.Back > 0);
						if (lines.Count > 0) triangles = piece.Cut.Repaint(triangles, lines);
					}
					List<int> kept = piece.Cut.Cut(triangles);
					piece.NewTriangles[s] = piece.IsMirrored ? new List<int>(Flip(kept)) : kept;
				}
			}
		}

		// ---- changing the interior ----

		static void Apply(Side side, List<Piece> pieces)
		{
			Interior interior = side.Interior;
			foreach (Piece piece in pieces)
			{
				if (piece.IsHatch || !(piece.Cut.Changed || (piece.IsProp && piece.Prop.IsRemoved))) continue;
				if (piece.Filter != null)
				{
					if (!interior.Originals.ContainsKey(piece.Filter)) interior.Originals.Add(piece.Filter, piece.Filter.sharedMesh);
					piece.Filter.sharedMesh = Build(piece, interior);
				}
				else if (piece.Collider != null)
				{
					piece.Collider.enabled = false;
					interior.DisabledColliders.Add(piece.Collider);
					AddCollider(piece.Collider.transform, Build(piece, interior), interior.AddedColliders);
				}
			}
		}

		static void AddCollider(Transform parent, Mesh mesh, List<GameObject> added)
		{
			if (mesh.vertexCount == 0 || mesh.GetIndexCount(0) == 0) return;
			GameObject holder = new GameObject("FreeBuildIVA collider");
			holder.transform.SetParent(parent, false);
			holder.layer = KerbalLayer;
			holder.AddComponent<MeshCollider>().sharedMesh = mesh;
			added.Add(holder);
		}

		static Mesh Build(Piece piece, Interior interior)
		{
			List<MeshCut.Blend> blends = piece.Cut.Added;
			Mesh mesh = new Mesh { name = "FreeBuildIVA cut" };
			int count = piece.Vertices.Length + blends.Count;
			if (count > 65000) mesh.indexFormat = IndexFormat.UInt32;

			mesh.vertices = Extend(piece.Vertices, blends, (a, b, t) => a + (b - a) * t);
			if (Has(piece.Normals, piece)) mesh.normals = Extend(piece.Normals, blends, (a, b, t) => (a + (b - a) * t).normalized);
			if (Has(piece.Tangents, piece)) mesh.tangents = Extend(piece.Tangents, blends, (a, b, t) => new Vector4(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w));
			if (Has(piece.UV, piece)) mesh.uv = Extend(piece.UV, blends, (a, b, t) => a + (b - a) * t, piece.Cut.NewUV);
			if (Has(piece.UV2, piece)) mesh.uv2 = Extend(piece.UV2, blends, (a, b, t) => a + (b - a) * t);
			if (Has(piece.Colors, piece)) mesh.colors32 = Extend(piece.Colors, blends, (a, b, t) => Color32.Lerp(a, b, t));

			mesh.subMeshCount = piece.NewTriangles.Length;
			for (int s = 0; s < piece.NewTriangles.Length; ++s) mesh.SetTriangles(piece.NewTriangles[s], s);
			mesh.RecalculateBounds();
			interior.AddedMeshes.Add(mesh);
			return mesh;
		}

		static bool Has<T>(T[] values, Piece piece) { return values != null && values.Length == piece.Vertices.Length && values.Length > 0; }

		static T[] Extend<T>(T[] values, List<MeshCut.Blend> blends, Func<T, T, float, T> blend, Dictionary<int, T> replaced = null)
		{
			T[] result = new T[values.Length + blends.Count];
			Array.Copy(values, result, values.Length);
			for (int i = 0; i < blends.Count; ++i)
			{
				int n = values.Length + i;
				if (replaced == null || !replaced.TryGetValue(n, out result[n])) result[n] = blend(result[blends[i].A], result[blends[i].B], blends[i].T);
			}
			return result;
		}

		static void Restore(Interior interior)
		{
			foreach (KeyValuePair<MeshFilter, Mesh> pair in interior.Originals)
			{
				if (pair.Key != null) pair.Key.sharedMesh = pair.Value;
			}
			foreach (GameObject added in interior.AddedColliders)
			{
				if (added == null) continue;
				added.SetActive(false); // Destroy waits until the end of the frame
				UnityEngine.Object.Destroy(added);
			}
			foreach (Collider collider in interior.DisabledColliders)
			{
				if (collider != null) collider.enabled = true;
			}
			foreach (Mesh mesh in interior.AddedMeshes) UnityEngine.Object.Destroy(mesh);
			interior.Originals.Clear();
			interior.AddedColliders.Clear();
			interior.DisabledColliders.Clear();
			interior.AddedMeshes.Clear();
		}

		static void AddLining(Side side, Lining lining, List<Piece> pieces)
		{
			side.Lining = new GameObject(LiningName);
			side.Lining.transform.SetParent(side.Interior.Model.transform, false);
			side.Lining.layer = InteriorLayer;
			if (lining.Points.Count == 0) return;

			// On the layer of the walls it carries on from. A cabin's own lamps often shine on just one of the two layers its
			// pieces can be on, and on the other one the lining would be much darker than the wall beside it.
			int onInterior = 0, onKerbals = 0;
			foreach (KeyValuePair<int, List<int>> part in lining.Triangles)
			{
				int look = part.Key >= Lining.Plain ? part.Key % Lining.Plain : part.Key;
				if (look < 0 || look / 64 >= pieces.Count || pieces[look / 64].Filter == null) continue;
				int layer = pieces[look / 64].Filter.gameObject.layer;
				if (layer == InteriorLayer) onInterior += part.Value.Count; else if (layer == KerbalLayer) onKerbals += part.Value.Count;
			}
			if (onKerbals > onInterior) side.Lining.layer = KerbalLayer;

			Matrix4x4 toInterior = side.InteriorToJoint.inverse;
			Vector3[] points = new Vector3[lining.Points.Count], normals = new Vector3[points.Length];
			Vector4[] tangents = new Vector4[points.Length];
			for (int i = 0; i < points.Length; ++i)
			{
				points[i] = toInterior.MultiplyPoint3x4(lining.Points[i]);
				normals[i] = toInterior.MultiplyVector(lining.Normals[i]).normalized;
				// (a surface facing straight along the join has no "across": without a real tangent a bump-mapped material shades it nearly black)
				Vector3 across = Vector3.Cross(lining.Normals[i], Vector3.forward);
				if (across.sqrMagnitude < 0.01f) across = Vector3.Cross(lining.Normals[i], Vector3.up);
				Vector3 along = toInterior.MultiplyVector(across).normalized;
				tangents[i] = new Vector4(along.x, along.y, along.z, 1);
			}

			Mesh mesh = new Mesh { name = LiningName };
			if (points.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
			mesh.vertices = points;
			mesh.normals = normals;
			mesh.tangents = tangents;
			mesh.uv = lining.UV.ToArray();
			mesh.uv2 = lining.Light.ToArray();
			mesh.subMeshCount = lining.Triangles.Count;
			Material[] materials = new Material[lining.Triangles.Count];
			int n = 0;
			foreach (KeyValuePair<int, List<int>> part in lining.Triangles)
			{
				mesh.SetTriangles(part.Value, n);
				materials[n++] = MaterialFor(part.Key, pieces, lining);
			}
			mesh.RecalculateBounds();
			side.Lining.AddComponent<MeshFilter>().sharedMesh = mesh;
			side.Lining.AddComponent<MeshRenderer>().sharedMaterials = materials;

			Mesh solid = new Mesh { name = LiningName };
			solid.vertices = lining.SolidPoints.ConvertAll(p => toInterior.MultiplyPoint3x4(p)).ToArray();
			solid.triangles = lining.SolidTriangles.ToArray();
			solid.RecalculateBounds();
			AddCollider(side.Lining.transform, solid, new List<GameObject>());
		}

		static Material frame;

		static Material Frame
		{
			get
			{
				if (frame != null) return frame;
				Texture2D plain = new Texture2D(4, 4, TextureFormat.RGBA32, false);
				Color[] colors = new Color[16];
				for (int i = 0; i < colors.Length; ++i) colors[i] = new Color(0.36f, 0.38f, 0.41f, 0.5f);
				plain.SetPixels(colors);
				plain.Apply();
				frame = new Material(Shader.Find("KSP/Specular") ?? Shader.Find("KSP/Diffuse") ?? Shader.Find("Standard")) { name = "FreeBuildIVA frame", mainTexture = plain };
				if (frame.HasProperty("_SpecColor")) frame.SetColor("_SpecColor", new Color(0.3f, 0.3f, 0.3f, 1));
				if (frame.HasProperty("_Shininess")) frame.SetFloat("_Shininess", 0.3f);
				return frame;
			}
		}

		static readonly Dictionary<Material, Dictionary<int, Material>> plain = new Dictionary<Material, Dictionary<int, Material>>();
		static Texture2D noBumps;

		// A material in one plain colour (see Lining.PlainLook)
		static Material Plain(Material material, Color32 colour)
		{
			if (material == null) return null;
			Dictionary<int, Material> copies;
			if (!plain.TryGetValue(material, out copies))
			{
				foreach (Material gone in new List<Material>(plain.Keys)) if (gone == null) plain.Remove(gone); // (their cabins have been unloaded)
				plain.Add(material, copies = new Dictionary<int, Material>());
			}
			int key = colour.r | colour.g << 8 | colour.b << 16 | colour.a << 24;
			Material copy;
			if (copies.TryGetValue(key, out copy) && copy != null) return copy;

			Texture2D swatch = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "FreeBuildIVA plain" };
			Color32[] dots = new Color32[16];
			for (int i = 0; i < dots.Length; ++i) dots[i] = colour;
			swatch.SetPixels32(dots);
			swatch.Apply();
			copy = new Material(material) { name = material.name + " (plain)", mainTexture = swatch };
			if (material.HasProperty("_BumpMap") && material.GetTexture("_BumpMap") != null)
			{
				if (noBumps == null)
				{
					// (the game's shaders read a bump's lean from the alpha and the green, so those two are the ones in the middle)
					noBumps = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "FreeBuildIVA no bumps" };
					Color32[] level = new Color32[16];
					for (int i = 0; i < level.Length; ++i) level[i] = new Color32(255, 128, 255, 128);
					noBumps.SetPixels32(level);
					noBumps.Apply();
				}
				copy.SetTexture("_BumpMap", noBumps);
			}
			copies[key] = copy;
			return copy;
		}

		static Material MaterialFor(int look, List<Piece> pieces, Lining lining)
		{
			if (look == Lining.FrameLook) return Frame;
			if (look >= Lining.Plain)
			{
				Color32 colour = lining.PlainColours[look / Lining.Plain - 1];
				look %= Lining.Plain;
				Material[] materials = pieces[look / 64].Materials;
				return Plain(materials[Math.Min(look % 64, materials.Length - 1)], colour);
			}
			if (look >= 0)
			{
				Material[] materials = pieces[look / 64].Materials;
				return materials[Math.Min(look % 64, materials.Length - 1)];
			}
			// nothing to copy, so use anything solid from this cabin. A missing material shows up bright pink.
			foreach (Piece piece in pieces)
			{
				if (piece.CanCopyLook == null) continue;
				for (int i = 0; i < piece.CanCopyLook.Length; ++i) if (piece.CanCopyLook[i]) return piece.Materials[i];
			}
			return null;
		}

		// The frame and tunnel. The hatch object itself has to stay switched on for FreeIva.
		static void HideHatch(Side side)
		{
			if (side.Hatch.internalProp.hasModel)
			{
				foreach (Transform child in side.Hatch.transform) HidePiece(side, child.gameObject);
			}
			else if (side.Hatch.tubeTransform != null)
			{
				HidePiece(side, side.Hatch.tubeTransform.gameObject);
			}
		}

		static void HidePiece(Side side, GameObject piece)
		{
			if (!piece.activeSelf) return;
			piece.SetActive(false);
			if (!side.HiddenHatch.Contains(piece)) side.HiddenHatch.Add(piece);
		}

		// Work on a background thread, so the game doesn't stutter
		class Task
		{
			volatile bool done;
			public bool Done { get { return done; } }
			public string Error { get; private set; }

			public Task(Action work)
			{
				ThreadPool.QueueUserWorkItem(unused =>
				{
					try { work(); }
					catch (Exception e) { Error = e.ToString(); }
					done = true;
				});
			}
		}
	}
}
