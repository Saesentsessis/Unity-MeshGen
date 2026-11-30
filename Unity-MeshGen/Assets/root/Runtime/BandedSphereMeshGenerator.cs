using System;
using System.Runtime.CompilerServices;
using Saesentsessis.MeshGeneration.Shapes;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saesentsessis.MeshGeneration
{
	public static partial class MeshGenerator
	{
		/// <summary>
		/// Creates a closed banded sphere descriptor, that could be passed into <see cref="CreateBandedSphereMesh"/>:
		/// the hollow half-sphere of <paramref name="bandVertexCounts"/> and its reflection through the centre.
		/// </summary>
		/// <param name="bandVertexCounts">
		/// Per-band vertex counts of one half, from the equator to the pole. Each band should have at least 3 vertices.
		/// Passed to the resulting structure without a copy; use <see cref="CreateBandedSphereMeshDescriptorWithCopy"/>
		/// to keep your array.
		/// </param>
		/// <returns>
		/// A disposable banded sphere descriptor, owned by the caller.
		/// Don't forget to call Dispose() or wrap that structure inside a using block.
		/// </returns>
		public static BandedSphereMeshDescriptor CreateBandedSphereMeshDescriptor(in NativeArray<int> bandVertexCounts)
		{
			var halfSphere = CreateHollowHalfSphereMeshDescriptor(bandVertexCounts);
			CheckBandedSphereCounts(halfSphere);
			return new BandedSphereMeshDescriptor(halfSphere);
		}

		/// <summary>
		/// Same as <see cref="CreateBandedSphereMeshDescriptor(in Unity.Collections.NativeArray{int})"/>, but does not
		/// perform any safety checks. Use it only if you are certain in the data you are providing.
		/// </summary>
		public static void CreateBandedSphereMeshDescriptor(in NativeArray<int> bandVertexCounts,
			out BandedSphereMeshDescriptor descriptor)
		{
			CreateHollowHalfSphereMeshDescriptor(bandVertexCounts, out var halfSphere);
			descriptor = new BandedSphereMeshDescriptor(halfSphere);
		}

		/// <summary>
		/// Creates a closed banded sphere descriptor from a copy of <paramref name="bandVertexCounts"/>.
		/// </summary>
		/// <param name="bandVertexCounts">
		/// Per-band vertex counts of one half, from the equator to the pole. Each band should have at least 3 vertices.
		/// </param>
		/// <param name="allocator">An allocator for an internal buffers.</param>
		/// <returns>
		/// A disposable banded sphere descriptor, owned by the caller.
		/// Don't forget to call Dispose() or wrap that structure inside a using block.
		/// </returns>
		public static BandedSphereMeshDescriptor CreateBandedSphereMeshDescriptorWithCopy(
			in NativeArray<int> bandVertexCounts, Allocator allocator)
		{
			var localVertexCounts = new NativeArray<int>(bandVertexCounts, allocator);

			return CreateBandedSphereMeshDescriptor(in localVertexCounts);
		}

		/// <summary>
		/// Creates a closed banded sphere descriptor whose halves have the bands
		/// <see cref="CreateHollowHalfSphereMeshDescriptor(int, Allocator)"/> picks for <paramref name="baseResolution"/>.
		/// </summary>
		/// <param name="baseResolution">Resolution of the equator, the largest band.</param>
		/// <param name="allocator">An allocator for an internal buffers.</param>
		/// <returns>
		/// A disposable banded sphere descriptor, owned by the caller.
		/// Don't forget to call Dispose() or wrap that structure inside a using block.
		/// </returns>
		public static BandedSphereMeshDescriptor CreateBandedSphereMeshDescriptor(int baseResolution, Allocator allocator)
		{
			var halfSphere = CreateHollowHalfSphereMeshDescriptor(baseResolution, allocator);

			try
			{
				CheckBandedSphereCounts(halfSphere);
			}
			catch
			{
				// The bands were allocated here, not by the caller.
				halfSphere.Dispose();
				throw;
			}

			return new BandedSphereMeshDescriptor(halfSphere);
		}

		/// <summary>
		/// Generates banded sphere mesh data from <see cref="BandedSphereMeshDescriptor"/>.
		/// There are zero safety checks inside this method, so the caller should ensure, that the provided
		/// native arrays are correctly sized and that the descriptor contains valid data.
		/// </summary>
		/// <param name="descriptor">Banded sphere descriptor.</param>
		/// <param name="vertices">Resulting vertex buffer, owned by the caller.</param>
		/// <param name="indices">Resulting index buffer, owned by the caller.</param>
		/// <param name="baseVertexIndex">Optional index offset.</param>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static unsafe void GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor descriptor,
			NativeArray<float3> vertices, NativeArray<ushort> indices, ushort baseVertexIndex = 0)
		{
			GenerateBandedSphereMeshData(descriptor, (float3*)vertices.GetUnsafePtr(), (ushort*)indices.GetUnsafePtr(),
				baseVertexIndex);
		}

		/// <inheritdoc cref="GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor, NativeArray{float3}, NativeArray{ushort}, ushort)"/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static unsafe void GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor descriptor,
			NativeSlice<float3> vertices, NativeSlice<ushort> indices, ushort baseVertexIndex = 0)
		{
			GenerateBandedSphereMeshData(descriptor, (float3*)vertices.GetUnsafePtr(), (ushort*)indices.GetUnsafePtr(),
				baseVertexIndex);
		}

		/// <inheritdoc cref="GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor, NativeArray{float3}, NativeArray{ushort}, ushort)"/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static unsafe void GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor descriptor,
			NativeArray<float3> vertices, NativeArray<int> indices, int baseVertexIndex = 0)
		{
			GenerateBandedSphereMeshData(descriptor, (float3*)vertices.GetUnsafePtr(), (int*)indices.GetUnsafePtr(),
				baseVertexIndex);
		}

		/// <inheritdoc cref="GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor, NativeArray{float3}, NativeArray{ushort}, ushort)"/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static unsafe void GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor descriptor,
			NativeSlice<float3> vertices, NativeSlice<int> indices, int baseVertexIndex = 0)
		{
			GenerateBandedSphereMeshData(descriptor, (float3*)vertices.GetUnsafePtr(), (int*)indices.GetUnsafePtr(),
				baseVertexIndex);
		}

		/// <summary>
		/// Uses AdvancedMeshAPI to populate the mesh data.
		/// </summary>
		/// <param name="descriptor">Banded sphere descriptor.</param>
		/// <returns>New banded sphere mesh instance, owned by the caller.</returns>
		public static Mesh CreateBandedSphereMesh(in BandedSphereMeshDescriptor descriptor)
		{
			if (descriptor.VertexCount < 5)
				throw new ArgumentOutOfRangeException(nameof(descriptor.VertexCount), descriptor.VertexCount,
					"Vertex count should be in range [5 : 2147483647].");

			var meshDataArray = Mesh.AllocateWritableMeshData(1);
			var use32BitIndexing = descriptor.VertexCount > ushort.MaxValue + 1;

			try
			{
				var meshData = meshDataArray[0];
				var subMesh = BeginClosedSphereMesh(meshData, descriptor.VertexCount, descriptor.IndexCount, use32BitIndexing);
				var vertices = meshData.GetVertexData<float3>();

				if (use32BitIndexing)
					GenerateBandedSphereMeshData(descriptor, vertices, meshData.GetIndexData<int>());
				else
					GenerateBandedSphereMeshData(descriptor, vertices, meshData.GetIndexData<ushort>());

				return EndClosedSphereMesh(meshDataArray, subMesh);
			}
			catch
			{
				meshDataArray.Dispose();
				throw;
			}
		}

		/// <summary>
		/// Update flags of the closed sphere meshes: the generators write valid data and set the bounds themselves.
		/// </summary>
		private const MeshUpdateFlags ClosedSphereMeshFlags = MeshUpdateFlags.DontNotifyMeshUsers
		                                                      | MeshUpdateFlags.DontRecalculateBounds
		                                                      | MeshUpdateFlags.DontValidateIndices
		                                                      // Mesh LODs (and this flag) exist from Unity 6000.2.
#if UNITY_6000_2_OR_NEWER
		                                                      | MeshUpdateFlags.DontValidateLodRanges
#endif
			;

		/// <summary>
		/// Sets up one submesh of positions only, bounded by the unit sphere.
		/// </summary>
		private static SubMeshDescriptor BeginClosedSphereMesh(Mesh.MeshData meshData, int vertexCount, int indexCount,
			bool use32BitIndexing)
		{
			meshData.SetVertexBufferParams(vertexCount, new VertexAttributeDescriptor(VertexAttribute.Position));
			meshData.SetIndexBufferParams(indexCount, use32BitIndexing ? IndexFormat.UInt32 : IndexFormat.UInt16);
			meshData.subMeshCount = 1;

			var subMesh = new SubMeshDescriptor(0, indexCount)
			{
				bounds = new Bounds(Vector3.zero, new Vector3(2f, 2f, 2f))
			};
			meshData.SetSubMesh(0, subMesh, ClosedSphereMeshFlags);

			return subMesh;
		}

		private static Mesh EndClosedSphereMesh(Mesh.MeshDataArray meshDataArray, SubMeshDescriptor subMesh)
		{
			var result = new Mesh();
			Mesh.ApplyAndDisposeWritableMeshData(meshDataArray, result, ClosedSphereMeshFlags);
			result.bounds = subMesh.bounds;

			return result;
		}

		/// <summary>
		/// The sphere doubles the half sphere's counts (less the shared equator); both must stay ints.
		/// </summary>
		private static void CheckBandedSphereCounts(in HollowHalfSphereMeshDescriptor halfSphere)
		{
			if (2L * halfSphere.VertexCount - halfSphere.Resolution > int.MaxValue)
				throw new OverflowException("Unable to create BandedSphereMeshDescriptor: vertex count must be less or equal to 2147483647.");

			if (2L * halfSphere.IndexCount > int.MaxValue)
				throw new OverflowException("Unable to create BandedSphereMeshDescriptor: index count must be less or equal to 2147483647.");
		}

		private static unsafe void GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor descriptor,
			float3* verticesPtr, ushort* indicesPtr, ushort baseVertexIndex)
		{
			var halfSphere = descriptor.HalfSphere;
			GenerateHollowHalfSphereMeshData(halfSphere.BandVertexCounts, halfSphere.VertexCount, verticesPtr, indicesPtr,
				baseVertexIndex);
			ReflectHalfSphere(verticesPtr, halfSphere.BandVertexCounts, halfSphere.VertexCount, indicesPtr,
				halfSphere.IndexCount, baseVertexIndex);
		}

		private static unsafe void GenerateBandedSphereMeshData(in BandedSphereMeshDescriptor descriptor,
			float3* verticesPtr, int* indicesPtr, int baseVertexIndex)
		{
			var halfSphere = descriptor.HalfSphere;
			GenerateHollowHalfSphereMeshData(halfSphere.BandVertexCounts, halfSphere.VertexCount, verticesPtr, indicesPtr,
				baseVertexIndex);
			ReflectHalfSphere(verticesPtr, halfSphere.BandVertexCounts, halfSphere.VertexCount, indicesPtr,
				halfSphere.IndexCount, baseVertexIndex);
		}

		/// <summary>
		/// Appends the lower half after the upper one already written: the upper half reflected through the centre
		/// (every coordinate negated), so opposite views of the sphere match. The equator is shared and stays put. Each
		/// lower ring starts at the vertex that puts it ahead of the ring above it by less than one step of the coarser
		/// of the two, as close as possible to the half step the upper rings use (<see cref="LowerRingStart"/>): that
		/// is the arrangement <see cref="MeshGeneratorUtils.BridgeCircleLoops(int*, int, int, int, int)"/> triangulates,
		/// and its triangles depend only on the ring sizes and starts, so the upper triangles serve with their indices
		/// moved past the upper half (the apex maps onto the lower apex, the last vertex) and their winding reversed,
		/// since the reflection flips it. Even rings land on their upper ring's angles; odd rings cannot.
		/// </summary>
		[Unity.Burst.CompilerServices.SkipLocalsInit]
		[BurstCompile(DisableSafetyChecks = true, FloatMode = FloatMode.Fast)]
		private static unsafe void ReflectHalfSphere(float3* verticesPtr, in NativeArray<int>.ReadOnly bandVertexCounts,
			int halfVertexCount, ushort* indicesPtr, int halfIndexCount, ushort baseVertexIndex)
		{
			var equatorCount = bandVertexCounts[0];
			ReflectHalfSphereVertices(verticesPtr, bandVertexCounts, halfVertexCount);

			var shift = halfVertexCount - equatorCount;
			var equatorEnd = baseVertexIndex + equatorCount;
			var lowerPtr = indicesPtr + halfIndexCount;

			for (var i = 0; i < halfIndexCount; i += 3)
			{
				int a = indicesPtr[i], b = indicesPtr[i + 1], c = indicesPtr[i + 2];
				lowerPtr[i] = (ushort)(a < equatorEnd ? a : a + shift);
				lowerPtr[i + 1] = (ushort)(c < equatorEnd ? c : c + shift);
				lowerPtr[i + 2] = (ushort)(b < equatorEnd ? b : b + shift);
			}
		}

		[Unity.Burst.CompilerServices.SkipLocalsInit]
		[BurstCompile(DisableSafetyChecks = true, FloatMode = FloatMode.Fast)]
		private static unsafe void ReflectHalfSphere(float3* verticesPtr, in NativeArray<int>.ReadOnly bandVertexCounts,
			int halfVertexCount, int* indicesPtr, int halfIndexCount, int baseVertexIndex)
		{
			var equatorCount = bandVertexCounts[0];
			ReflectHalfSphereVertices(verticesPtr, bandVertexCounts, halfVertexCount);

			var shift = halfVertexCount - equatorCount;
			var equatorEnd = baseVertexIndex + equatorCount;
			var lowerPtr = indicesPtr + halfIndexCount;

			for (var i = 0; i < halfIndexCount; i += 3)
			{
				int a = indicesPtr[i], b = indicesPtr[i + 1], c = indicesPtr[i + 2];
				lowerPtr[i] = a < equatorEnd ? a : a + shift;
				lowerPtr[i + 1] = c < equatorEnd ? c : c + shift;
				lowerPtr[i + 2] = b < equatorEnd ? b : b + shift;
			}
		}

		/// <summary>
		/// Lower ring b's vertex j is upper ring b's vertex (j + start_b) mod n_b, negated (<see cref="LowerRingStart"/>);
		/// then the lower apex.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static unsafe void ReflectHalfSphereVertices(float3* verticesPtr, in NativeArray<int>.ReadOnly bandVertexCounts,
			int halfVertexCount)
		{
			var upperPtr = verticesPtr + bandVertexCounts[0];
			var lowerPtr = verticesPtr + halfVertexCount;

			// Angles of each ring's first vertex: upper (the half sphere's half-step offsets) and lower (as stored).
			var previousCount = bandVertexCounts[0];
			var previousUpperAngle = 0f;
			var previousLowerAngle = 0f;

			for (var band = 1; band < bandVertexCounts.Length; band++)
			{
				var count = bandVertexCounts[band];
				var upperAngle = previousUpperAngle + math.PI / previousCount;
				var start = LowerRingStart(count, previousCount, upperAngle, previousLowerAngle);

				// The ring from its vertex start to its end, then from its beginning: no modulo per vertex.
				for (var j = 0; j < count - start; j++)
					lowerPtr[j] = -upperPtr[j + start];

				for (var j = count - start; j < count; j++)
					lowerPtr[j] = -upperPtr[j - (count - start)];

				previousLowerAngle = upperAngle + math.PI + math.PI2 * start / count;
				previousUpperAngle = upperAngle;
				previousCount = count;
				upperPtr += count;
				lowerPtr += count;
			}

			*lowerPtr = -*upperPtr;
		}

		/// <summary>
		/// Which reflected vertex of a ring of <paramref name="count"/> starts its lower ring. Reflected vertex k sits at
		/// <paramref name="upperAngle"/> + π + 2πk / count. The pick is the one ahead of the ring above it (first vertex at
		/// <paramref name="previousLowerAngle"/>, <paramref name="previousCount"/> vertices) by an offset in
		/// [0, coarser step), nearest to the upper rings' offset of half the ring above's step. For an even ring that is
		/// k = count / 2, its upper ring's own angles.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static int LowerRingStart(int count, int previousCount, float upperAngle, float previousLowerAngle)
		{
			var step = math.PI2 / count;
			var coarserStep = math.PI2 / math.min(count, previousCount);
			var target = math.PI / previousCount;

			// Offset of reflected vertex 0 from the ring above, then the vertex nearest the target offset.
			var baseOffset = upperAngle + math.PI - previousLowerAngle;
			var start = (int)math.round((target - baseOffset) / step);
			var offset = baseOffset + start * step;

			// Keep the offset inside [0, coarser step): a step forwards or back is enough, the window is at least one
			// step wide. A small tolerance keeps exact ties (an even ring's own angle) from flipping.
			const float tolerance = 1e-4f;
			if (offset < -tolerance)
				start++;
			else if (offset >= coarserStep - tolerance)
				start--;

			start %= count;
			return start < 0 ? start + count : start;
		}
	}
}
