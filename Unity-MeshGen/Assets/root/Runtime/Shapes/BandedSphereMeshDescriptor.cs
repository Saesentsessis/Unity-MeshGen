using System;
using Unity.Burst;
using Unity.Collections;

namespace Saesentsessis.MeshGeneration.Shapes
{
	/// <summary>
	/// A closed unit sphere made of bands: a <see cref="HollowHalfSphereMeshDescriptor"/> (band 0 is the equator at
	/// z = 0, the apex at z = 1) and its reflection through the centre (every coordinate negated, so opposite views
	/// match), sharing the equator. Owns the half sphere's band array: dispose it.
	/// </summary>
	public struct BandedSphereMeshDescriptor : IEquatable<BandedSphereMeshDescriptor>, IDisposable
	{
		public readonly int VertexCount;
		public readonly int IndexCount;

		private HollowHalfSphereMeshDescriptor _halfSphere;

		/// <summary>
		/// Wraps <paramref name="halfSphere"/> (taking ownership of it): the sphere is it plus its reflection.
		/// </summary>
		public BandedSphereMeshDescriptor(HollowHalfSphereMeshDescriptor halfSphere)
		{
			// The reflection repeats every vertex but the equator's, and every triangle.
			VertexCount = 2 * halfSphere.VertexCount - halfSphere.Resolution;
			IndexCount = 2 * halfSphere.IndexCount;
			_halfSphere = halfSphere;
		}

		/// <summary>
		/// Vertex count of the equator, the largest band.
		/// </summary>
		public readonly int Resolution => _halfSphere.Resolution;

		/// <summary>
		/// Vertex counts of one half's bands, from the equator to the pole.
		/// </summary>
		public NativeArray<int>.ReadOnly BandVertexCounts => _halfSphere.BandVertexCounts;

		/// <summary>
		/// The upper half (z ≥ 0), which is also the first <see cref="HollowHalfSphereMeshDescriptor.VertexCount"/>
		/// vertices and the first half of the indices of the sphere's mesh. It shares this descriptor's band array:
		/// don't dispose it separately.
		/// </summary>
		public readonly HollowHalfSphereMeshDescriptor HalfSphere => _halfSphere;

		public bool Equals(BandedSphereMeshDescriptor other)
		{
			return VertexCount == other.VertexCount && IndexCount == other.IndexCount
			       && _halfSphere.Equals(other._halfSphere);
		}

		[BurstDiscard]
		public override bool Equals(object obj)
		{
			return obj is BandedSphereMeshDescriptor other && Equals(other);
		}

		public override int GetHashCode()
		{
			return HashCode.Combine(VertexCount, IndexCount, _halfSphere);
		}

		public static bool operator ==(BandedSphereMeshDescriptor left, BandedSphereMeshDescriptor right)
		{
			return left.Equals(right);
		}

		public static bool operator !=(BandedSphereMeshDescriptor left, BandedSphereMeshDescriptor right)
		{
			return !left.Equals(right);
		}

		public void Dispose()
		{
			_halfSphere.Dispose();
			_halfSphere = default;
		}
	}
}
