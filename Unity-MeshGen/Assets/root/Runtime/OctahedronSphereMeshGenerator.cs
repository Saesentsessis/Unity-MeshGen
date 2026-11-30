using System;
using System.Runtime.CompilerServices;
using Saesentsessis.MeshGeneration.Shapes;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace Saesentsessis.MeshGeneration
{
	public static partial class MeshGenerator
	{
		/// <summary>
		/// Largest resolution whose index count fits an int: 24 (resolution + 1)² ≤ 2147483647.
		/// </summary>
		public const int MaxOctahedronSphereResolution = 9458;

		/// <summary>
		/// Creates an octahedron sphere descriptor, that could be passed into <see cref="CreateOctahedronSphereMesh"/>.
		/// </summary>
		/// <remarks>
		/// Resolution 127 and higher overflows 16-bit indexing, doubling the memory the indices take.
		/// </remarks>
		/// <param name="resolution">
		/// Vertices added inside each octahedron edge, from 0 (the bare octahedron: 6 vertices, 8 triangles) to
		/// <see cref="MaxOctahedronSphereResolution"/>.
		/// </param>
		/// <param name="mapping">How the vertices are moved onto the sphere.</param>
		/// <returns>An octahedron sphere descriptor.</returns>
		public static OctahedronSphereMeshDescriptor CreateOctahedronSphereMeshDescriptor(int resolution,
			OctahedronSphereMapping mapping)
		{
			if (resolution < 0 || resolution > MaxOctahedronSphereResolution)
				throw new ArgumentOutOfRangeException(nameof(resolution), resolution,
					$"Resolution should be in range [0 : {MaxOctahedronSphereResolution}].");

			if (mapping != OctahedronSphereMapping.CubicWarp && mapping != OctahedronSphereMapping.EqualArea)
				throw new ArgumentOutOfRangeException(nameof(mapping), mapping, "Unknown octahedron sphere mapping.");

			return new OctahedronSphereMeshDescriptor(resolution, mapping);
		}

		/// <summary>
		/// Generates octahedron sphere mesh data from <see cref="OctahedronSphereMeshDescriptor"/>.
		/// There are zero safety checks inside this method, so the caller should ensure, that the provided
		/// native arrays are correctly sized and that the descriptor contains valid data.
		/// </summary>
		/// <remarks>
		/// Vertex order: the north pole (0, 0, 1), the rings of the upper half from the pole down to the equator, the
		/// rings of the lower half from below the equator to the south pole, then the south pole (0, 0, -1). Each ring
		/// starts on the +x side and runs towards +y.
		/// </remarks>
		/// <param name="descriptor">Octahedron sphere descriptor.</param>
		/// <param name="vertices">Resulting vertex buffer, owned by the caller.</param>
		/// <param name="indices">Resulting index buffer, owned by the caller.</param>
		/// <param name="baseVertexIndex">Optional index offset.</param>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static unsafe void GenerateOctahedronSphereMeshData(in OctahedronSphereMeshDescriptor descriptor,
			NativeArray<float3> vertices, NativeArray<ushort> indices, ushort baseVertexIndex = 0)
		{
			GenerateOctahedronSphereMeshData(descriptor.SegmentsPerEdge, (int)descriptor.Mapping,
				(float3*)vertices.GetUnsafePtr(), (ushort*)indices.GetUnsafePtr(), baseVertexIndex);
		}

		/// <inheritdoc cref="GenerateOctahedronSphereMeshData(in OctahedronSphereMeshDescriptor, NativeArray{float3}, NativeArray{ushort}, ushort)"/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static unsafe void GenerateOctahedronSphereMeshData(in OctahedronSphereMeshDescriptor descriptor,
			NativeSlice<float3> vertices, NativeSlice<ushort> indices, ushort baseVertexIndex = 0)
		{
			GenerateOctahedronSphereMeshData(descriptor.SegmentsPerEdge, (int)descriptor.Mapping,
				(float3*)vertices.GetUnsafePtr(), (ushort*)indices.GetUnsafePtr(), baseVertexIndex);
		}

		/// <inheritdoc cref="GenerateOctahedronSphereMeshData(in OctahedronSphereMeshDescriptor, NativeArray{float3}, NativeArray{ushort}, ushort)"/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static unsafe void GenerateOctahedronSphereMeshData(in OctahedronSphereMeshDescriptor descriptor,
			NativeArray<float3> vertices, NativeArray<int> indices, int baseVertexIndex = 0)
		{
			GenerateOctahedronSphereMeshData(descriptor.SegmentsPerEdge, (int)descriptor.Mapping,
				(float3*)vertices.GetUnsafePtr(), (int*)indices.GetUnsafePtr(), baseVertexIndex);
		}

		/// <inheritdoc cref="GenerateOctahedronSphereMeshData(in OctahedronSphereMeshDescriptor, NativeArray{float3}, NativeArray{ushort}, ushort)"/>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static unsafe void GenerateOctahedronSphereMeshData(in OctahedronSphereMeshDescriptor descriptor,
			NativeSlice<float3> vertices, NativeSlice<int> indices, int baseVertexIndex = 0)
		{
			GenerateOctahedronSphereMeshData(descriptor.SegmentsPerEdge, (int)descriptor.Mapping,
				(float3*)vertices.GetUnsafePtr(), (int*)indices.GetUnsafePtr(), baseVertexIndex);
		}

		/// <summary>
		/// Uses AdvancedMeshAPI to populate the mesh data.
		/// </summary>
		/// <param name="descriptor">Octahedron sphere descriptor.</param>
		/// <returns>New octahedron sphere mesh instance, owned by the caller.</returns>
		public static Mesh CreateOctahedronSphereMesh(in OctahedronSphereMeshDescriptor descriptor)
		{
			if (descriptor.Resolution < 0 || descriptor.Resolution > MaxOctahedronSphereResolution)
				throw new ArgumentOutOfRangeException(nameof(descriptor.Resolution), descriptor.Resolution,
					$"Resolution should be in range [0 : {MaxOctahedronSphereResolution}].");

			var meshDataArray = Mesh.AllocateWritableMeshData(1);
			var use32BitIndexing = descriptor.VertexCount > ushort.MaxValue + 1;

			try
			{
				var meshData = meshDataArray[0];
				var subMesh = BeginClosedSphereMesh(meshData, descriptor.VertexCount, descriptor.IndexCount, use32BitIndexing);
				var vertices = meshData.GetVertexData<float3>();

				if (use32BitIndexing)
					GenerateOctahedronSphereMeshData(descriptor, vertices, meshData.GetIndexData<int>());
				else
					GenerateOctahedronSphereMeshData(descriptor, vertices, meshData.GetIndexData<ushort>());

				return EndClosedSphereMesh(meshDataArray, subMesh);
			}
			catch
			{
				meshDataArray.Dispose();
				throw;
			}
		}

		// The mapping is passed as an int: Burst's direct calls take primitives, pointers and structs.
		[Unity.Burst.CompilerServices.SkipLocalsInit]
		[BurstCompile(DisableSafetyChecks = true, FloatMode = FloatMode.Fast)]
		private static unsafe void GenerateOctahedronSphereMeshData(int segments, int mapping,
			float3* verticesPtr, ushort* indicesPtr, ushort baseVertexIndex)
		{
			PopulateOctahedronSphereVertices(verticesPtr, segments, mapping);
			TriangulateOctahedronSphere(new UInt16IndexWriter(indicesPtr), segments, baseVertexIndex);
		}

		[Unity.Burst.CompilerServices.SkipLocalsInit]
		[BurstCompile(DisableSafetyChecks = true, FloatMode = FloatMode.Fast)]
		private static unsafe void GenerateOctahedronSphereMeshData(int segments, int mapping,
			float3* verticesPtr, int* indicesPtr, int baseVertexIndex)
		{
			PopulateOctahedronSphereVertices(verticesPtr, segments, mapping);
			TriangulateOctahedronSphere(new Int32IndexWriter(indicesPtr), segments, baseVertexIndex);
		}

		/// <summary>
		/// Levels run from the north pole (0) to the south pole (2n). Level L's ring has 4w vertices, w = min(L, 2n − L)
		/// (one vertex at the poles), at |z| = 1 − w / n on the octahedron.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static int OctahedronRingWidth(int level, int segments) => math.min(level, 2 * segments - level);

		/// <summary>
		/// Index of level <paramref name="level"/>'s first vertex.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static int OctahedronRingStart(int level, int segments)
		{
			if (level <= segments)
				return level == 0 ? 0 : 1 + 2 * level * (level - 1);

			// Past the equator: everything down to the equator, then the lower rings above this one.
			var width = 2 * segments - level;
			return 1 + 2 * segments * (segments + 1) + 2 * ((segments - 1) * segments - width * (width + 1));
		}

		private static unsafe void PopulateOctahedronSphereVertices(float3* verticesPtr, int segments, int mapping)
		{
			var inverseSegments = 1f / segments;

			for (var level = 0; level <= 2 * segments; level++)
			{
				var width = OctahedronRingWidth(level, segments);
				var z = (1f - width * inverseSegments) * math.sign(segments - level);

				if (width == 0)
				{
					*verticesPtr++ = new float3(0f, 0f, z);
					continue;
				}

				// Quadrant q runs from corner q to corner q + 1 of the ring's diamond: +x, +y, -x, -y.
				for (var quadrant = 0; quadrant < 4; quadrant++)
				{
					var from = OctahedronCorner(quadrant);
					var to = OctahedronCorner(quadrant + 1);

					for (var step = 0; step < width; step++)
					{
						var xy = (width - step) * inverseSegments * from + step * inverseSegments * to;
						var point = new float3(xy, z);

						*verticesPtr++ = mapping == (int)OctahedronSphereMapping.EqualArea
							? EqualAreaOctahedronToSphere(point)
							: CubicWarpOctahedronToSphere(point);
					}
				}
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static float2 OctahedronCorner(int quadrant)
		{
			return (quadrant & 3) switch
			{
				0 => new float2(1f, 0f),
				1 => new float2(0f, 1f),
				2 => new float2(-1f, 0f),
				_ => new float2(0f, -1f)
			};
		}

		/// <summary>
		/// A point on the octahedron |x| + |y| + |z| = 1 (whose absolute coordinates are its barycentric coordinates in
		/// its face) to the sphere: each coordinate warped by s(t) = t (π/2 + t ((3 − π) + t (π/2 − 2))), the cubic with
		/// sin(tπ/2)'s values and slopes at 0 and 1, then normalized.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static float3 CubicWarpOctahedronToSphere(float3 point)
		{
			const float c1 = math.PI / 2f;
			const float c2 = 3f - math.PI;
			const float c3 = math.PI / 2f - 2f;

			var t = math.abs(point);
			var warped = t * (c1 + t * (c2 + t * c3));
			return math.normalize(math.sign(point) * warped);
		}

		/// <summary>
		/// Clarberg's equal-area mapping from the octahedron (|x| + |y| + |z| = 1, poles on z) to the sphere: with
		/// r = |x| + |y|, the point goes to height 1 − r², radius r √(2 − r²), at the angle (π/2) |y| / r from the x axis.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static float3 EqualAreaOctahedronToSphere(float3 point)
		{
			var t = math.abs(point);
			var r = t.x + t.y;

			if (r <= 0f)
				return new float3(0f, 0f, math.sign(point.z));

			math.sincos(math.PI / 2f * t.y / r, out var sin, out var cos);
			var radius = r * math.sqrt(2f - r * r);
			var sphere = new float3(radius * cos, radius * sin, 1f - r * r);

			return math.select(sphere, -sphere, point < 0f);
		}

		/// <summary>
		/// Upper half: per level L = 1..n, the band between ring L − 1 (inner) and ring L (outer); lower half the same
		/// between ring L (outer) and ring L + 1 (inner) for L = n..2n − 1, wound the other way (mirroring flips it).
		/// Per quadrant of a band whose outer ring has width w: w triangles pointing inwards, w − 1 pointing outwards.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static void TriangulateOctahedronSphere<TWriter>(TWriter writer, int segments, int baseVertexIndex)
			where TWriter : struct, IIndexWriter
		{
			for (var level = 1; level <= segments; level++)
				TriangulateOctahedronBand(ref writer, segments, level, level - 1, false, baseVertexIndex);

			for (var level = segments; level < 2 * segments; level++)
				TriangulateOctahedronBand(ref writer, segments, level, level + 1, true, baseVertexIndex);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static void TriangulateOctahedronBand<TWriter>(ref TWriter writer, int segments, int outerLevel,
			int innerLevel, bool flip, int baseVertexIndex)
			where TWriter : struct, IIndexWriter
		{
			var width = OctahedronRingWidth(outerLevel, segments);
			var outerStart = baseVertexIndex + OctahedronRingStart(outerLevel, segments);
			var innerStart = baseVertexIndex + OctahedronRingStart(innerLevel, segments);
			var outerCount = 4 * width;
			var innerWidth = width - 1;
			var innerCount = math.max(4 * innerWidth, 1);

			for (var quadrant = 0; quadrant < 4; quadrant++)
			{
				var outerFirst = quadrant * width;
				var innerFirst = quadrant * innerWidth;

				for (var step = 0; step < width; step++)
				{
					var outerA = outerStart + (outerFirst + step) % outerCount;
					var outerB = outerStart + (outerFirst + step + 1) % outerCount;
					var innerA = innerStart + (innerFirst + step) % innerCount;

					writer.Write(outerA, outerB, innerA, flip);

					if (step == width - 1)
						continue;

					var innerB = innerStart + (innerFirst + step + 1) % innerCount;
					writer.Write(innerA, outerB, innerB, flip);
				}
			}
		}

		private interface IIndexWriter
		{
			/// <summary>
			/// Appends triangle (a, b, c), or (a, c, b) when <paramref name="flip"/> is set.
			/// </summary>
			void Write(int a, int b, int c, bool flip);
		}

		private unsafe struct UInt16IndexWriter : IIndexWriter
		{
			private ushort* _indicesPtr;

			public UInt16IndexWriter(ushort* indicesPtr) => _indicesPtr = indicesPtr;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void Write(int a, int b, int c, bool flip)
			{
				_indicesPtr[0] = (ushort)a;
				_indicesPtr[1] = (ushort)(flip ? c : b);
				_indicesPtr[2] = (ushort)(flip ? b : c);
				_indicesPtr += 3;
			}
		}

		private unsafe struct Int32IndexWriter : IIndexWriter
		{
			private int* _indicesPtr;

			public Int32IndexWriter(int* indicesPtr) => _indicesPtr = indicesPtr;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void Write(int a, int b, int c, bool flip)
			{
				_indicesPtr[0] = a;
				_indicesPtr[1] = flip ? c : b;
				_indicesPtr[2] = flip ? b : c;
				_indicesPtr += 3;
			}
		}
	}
}
