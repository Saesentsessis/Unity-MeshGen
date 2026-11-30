using System;
using Unity.Burst;

namespace Saesentsessis.MeshGeneration.Shapes
{
	/// <summary>
	/// A closed unit sphere made from an octahedron (corners on ±x, ±y, ±z) whose edges are split into
	/// <see cref="SegmentsPerEdge"/> segments, each face subdivided into triangles and every vertex moved onto the sphere
	/// by <see cref="Mapping"/>.
	/// </summary>
	public readonly struct OctahedronSphereMeshDescriptor : IEquatable<OctahedronSphereMeshDescriptor>
	{
		/// <summary>
		/// Vertices added inside each octahedron edge; 0 is the bare octahedron.
		/// </summary>
		public readonly int Resolution;

		/// <summary>
		/// How the vertices are moved onto the sphere.
		/// </summary>
		public readonly OctahedronSphereMapping Mapping;

		public OctahedronSphereMeshDescriptor(int resolution, OctahedronSphereMapping mapping)
		{
			Resolution = resolution;
			Mapping = mapping;
		}

		/// <summary>
		/// Segments along each octahedron edge: <see cref="Resolution"/> + 1.
		/// </summary>
		public int SegmentsPerEdge => Resolution + 1;

		/// <summary>
		/// 4n² + 2 for n = <see cref="SegmentsPerEdge"/>: the vertices along the edges are shared by both faces.
		/// </summary>
		public int VertexCount => 4 * SegmentsPerEdge * SegmentsPerEdge + 2;

		/// <summary>
		/// 3 × 8n² for n = <see cref="SegmentsPerEdge"/>.
		/// </summary>
		public int IndexCount => 24 * SegmentsPerEdge * SegmentsPerEdge;

		public bool Equals(OctahedronSphereMeshDescriptor other)
		{
			return Resolution == other.Resolution && Mapping == other.Mapping;
		}

		[BurstDiscard]
		public override bool Equals(object obj)
		{
			return obj is OctahedronSphereMeshDescriptor other && Equals(other);
		}

		public override int GetHashCode()
		{
			return HashCode.Combine(Resolution, (int)Mapping);
		}

		public static bool operator ==(OctahedronSphereMeshDescriptor left, OctahedronSphereMeshDescriptor right)
		{
			return left.Equals(right);
		}

		public static bool operator !=(OctahedronSphereMeshDescriptor left, OctahedronSphereMeshDescriptor right)
		{
			return !left.Equals(right);
		}
	}
}
