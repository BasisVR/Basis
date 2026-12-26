using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
namespace Basis.Scripts.Drivers
{
    [BurstCompile]
    public struct BasisBatchPositionFilterJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> mode;
        [ReadOnly] public NativeArray<float3> rawInputs;
        [ReadOnly] public NativeArray<float4> tuning;
        [ReadOnly] public NativeArray<float2> trail;
        public NativeArray<BasisEuroVec3State> euroStates;
        public NativeArray<float3> fallbackStates;
        [WriteOnly] public NativeArray<float3> outputs;
        public float dt;
        public float4x4 playspaceToWorld;
        // Indexers, not UnsafeUtility: six arrays are indexed by the same i and nothing here checks
        // they are the same length, so a caller scheduling on one array's count while another is
        // short read/wrote off the end of a heap block with no diagnostic in any build. Burst strips
        // the container bounds check when ENABLE_UNITY_COLLECTIONS_CHECKS is off, so a player build
        // emits the same loads and stores it did before and the editor now catches the mismatch.
        public void Execute(int i)
        {
            byte m = mode[i];
            float3 x = rawInputs[i];

            if (m == (byte)BasisFilterMode.Passthrough)
            {
                outputs[i] = math.transform(playspaceToWorld, x);
                return;
            }

            float4 t = tuning[i];

            if (m == (byte)BasisFilterMode.Fallback)
            {
                float3 fs = BasisFilterMath.IsFinite(x) ? math.lerp(fallbackStates[i], x, t.w) : fallbackStates[i];
                if (!BasisFilterMath.IsFinite(fs)) fs = BasisFilterMath.IsFinite(x) ? x : float3.zero;
                fallbackStates[i] = fs;
                outputs[i] = math.transform(playspaceToWorld, fs);
                return;
            }

            BasisEuroVec3State st = euroStates[i];
            float3 result = BasisFilterMath.EuroVec3(ref st, x, math.max(dt, 1e-6f), t.x, t.y, t.z);
            euroStates[i] = st;
            outputs[i] = math.transform(playspaceToWorld, BasisFilterMath.LimitTrail(result, x, trail[i]));
        }
    }
    [BurstCompile]
    public struct BasisBatchRotationFilterJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> mode;
        [ReadOnly] public NativeArray<quaternion> rawInputs;
        [ReadOnly] public NativeArray<float4> tuning;
        [ReadOnly] public NativeArray<float2> trail;
        public NativeArray<BasisEuroQuatState> euroStates;
        public NativeArray<quaternion> fallbackStates;
        [WriteOnly] public NativeArray<quaternion> outputs;
        public float dt;
        public quaternion playspaceRotation;
        // See BasisBatchPositionFilterJob.Execute for why these are indexers and not UnsafeUtility.
        public void Execute(int i)
        {
            byte m = mode[i];
            quaternion q = rawInputs[i];

            if (m == (byte)BasisFilterMode.Passthrough)
            {
                outputs[i] = math.mul(playspaceRotation, q);
                return;
            }

            float4 t = tuning[i];

            if (m == (byte)BasisFilterMode.Fallback)
            {
                quaternion fs = BasisFilterMath.IsUnit(q) ? BasisFilterMath.SlerpShortest(fallbackStates[i], q, t.w) : fallbackStates[i];
                if (!BasisFilterMath.IsUnit(fs)) fs = BasisFilterMath.IsUnit(q) ? q : quaternion.identity;
                fallbackStates[i] = fs;
                outputs[i] = math.mul(playspaceRotation, fs);
                return;
            }

            BasisEuroQuatState st = euroStates[i];
            quaternion result = BasisFilterMath.EuroQuat(ref st, q, math.max(dt, 1e-6f), t.x, t.y, t.z);
            euroStates[i] = st;
            outputs[i] = math.mul(playspaceRotation, BasisFilterMath.LimitTrail(result, q, trail[i]));
        }
    }
    [BurstCompile]
    public struct BasisReadBoneWorldPoseJob : IJobParallelForTransform
    {
        public NativeArray<float3> Positions;
        public NativeArray<quaternion> Rotations;
        public void Execute(int index, TransformAccess transform)
        {
            transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
            Positions[index] = position;
            Rotations[index] = rotation;
        }
    }
    [BurstCompile]
    public struct BasisPoseScatterJob : IJobParallelForTransform
    {
        [ReadOnly] public NativeArray<int> WriteIndices;
        [ReadOnly] public NativeArray<float3> LocalPosition;
        [ReadOnly] public NativeArray<quaternion> LocalRotation;
        public void Execute(int index, TransformAccess transform)
        {
            int node = WriteIndices[index];
            transform.SetLocalPositionAndRotation(LocalPosition[node], LocalRotation[node]);
        }
    }
    [BurstCompile]
    public struct BasisPoseGatherJob : IJobParallelForTransform
    {
        public NativeArray<float3> LocalPosition;
        public NativeArray<quaternion> LocalRotation;
        public NativeArray<float3> LocalScale;
        public void Execute(int index, TransformAccess transform)
        {
            LocalPosition[index] = transform.localPosition;
            LocalRotation[index] = transform.localRotation;
            LocalScale[index] = transform.localScale;
        }
    }
    [BurstCompile]
    public static class BasisFilterMath
    {
        public static float Alpha(float cutoff, float dt)
        {
            float tau = 1.0f / (2.0f * math.PI * cutoff);
            return 1.0f / (1.0f + tau / math.max(dt, 1e-6f));
        }
        public static bool IsFinite(float3 v) => math.all(math.isfinite(v));
        public static bool IsUnit(quaternion q)
        {
            float lengthSq = math.lengthsq(q.value);
            return lengthSq > 0.5f && lengthSq < 2f;
        }
        public static float3 EuroVec3(ref BasisEuroVec3State st, float3 x, float dt, float minCutoff, float beta, float dCutoff)
        {
            if (!IsFinite(x)) return st.xHasPrev && IsFinite(st.hatX) ? st.hatX : float3.zero;
            if (st.xHasPrev && (!IsFinite(st.hatX) || !IsFinite(st.hatDx))) st = default;
            float3 prevHatX = st.xHasPrev ? st.hatX : x, dx = (prevHatX - x) / dt;
            float ad = Alpha(dCutoff, dt);
            if (st.dxHasPrev) st.hatDx = math.lerp(st.hatDx, dx, ad);
            else { st.hatDx = dx; st.dxHasPrev = true; }

            float cutoff = minCutoff + beta * math.length(st.hatDx), a = Alpha(cutoff, dt);

            if (st.xHasPrev) st.hatX = math.lerp(st.hatX, x, a);
            else { st.hatX = x; st.xHasPrev = true; }

            return st.hatX;
        }
        public static quaternion EuroQuat(ref BasisEuroQuatState st, quaternion q, float dt, float minCutoff, float beta, float dCutoff)
        {
            if (!IsUnit(q)) return st.hasPrev && IsUnit(st.prev) ? st.prev : quaternion.identity;
            if (st.hasPrev && (!IsUnit(st.prev) || !IsFinite(st.logVecState.hatDx))) st = default;
            if (!st.hasPrev)
            {
                st.hasPrev = true;
                st.prev = math.normalize(q);
                st.logVecState = default;
                return st.prev;
            }
            dt = math.max(dt, 1e-6f);
            float4 pv = st.prev.value, qv = q.value;
            if (math.dot(pv, qv) < 0f) qv = -qv;
            q = new quaternion(qv);
            float4 dv = math.mul(q, math.conjugate(st.prev)).value;
            float w = math.clamp(dv.w, -1f, 1f), sinHalf = math.sqrt(math.max(0f, 1f - w * w));
            float3 rate = sinHalf > 1e-6f ? dv.xyz * (2f * math.acos(w) / (sinHalf * dt)) : float3.zero;
            float ad = Alpha(dCutoff, dt);
            if (st.logVecState.dxHasPrev) st.logVecState.hatDx = math.lerp(st.logVecState.hatDx, rate, ad);
            else { st.logVecState.hatDx = rate; st.logVecState.dxHasPrev = true; }
            float cutoff = minCutoff + beta * math.length(st.logVecState.hatDx), a = Alpha(cutoff, dt);
            quaternion outQ = math.normalize(SlerpShortest(st.prev, q, a));
            if (!IsUnit(outQ))
            {
                st = default;
                return q;
            }
            st.prev = outQ;
            return outQ;
        }
        /// <summary>Distances up to limit.x are kept; beyond it they bend smoothly toward limit.x + limit.y. A zero limit.y keeps every distance.</summary>
        public static float LimitTrail(float distance, float2 limit)
        {
            return limit.y > 0f && distance > limit.x ? limit.x + limit.y * (1f - math.exp((limit.x - distance) / limit.y)) : distance;
        }
        /// <summary>The filtered position, no further from the raw one than the limit allows. The filter's own state is not touched.</summary>
        public static float3 LimitTrail(float3 filtered, float3 raw, float2 limit)
        {
            if (!(limit.y > 0f) || !IsFinite(raw))
            {
                return filtered;
            }
            float distance = math.distance(filtered, raw), kept = LimitTrail(distance, limit);
            return kept < distance ? raw + (filtered - raw) * (kept / distance) : filtered;
        }
        public static quaternion LimitTrail(quaternion filtered, quaternion raw, float2 limit)
        {
            if (!(limit.y > 0f) || !IsUnit(raw))
            {
                return filtered;
            }
            float4 step = math.mul(filtered, math.conjugate(raw)).value;
            float angle = 2f * math.atan2(math.length(step.xyz), math.abs(step.w)), kept = LimitTrail(angle, limit);
            return kept < angle ? math.normalize(SlerpShortest(raw, filtered, kept / angle)) : filtered;
        }
        public static quaternion SlerpShortest(quaternion a, quaternion b, float t)
        {
            float4 av = a.value, bv = b.value;
            float cosHalf = math.dot(av, bv);
            if (cosHalf < 0f) { bv = -bv; cosHalf = -cosHalf; }

            if (cosHalf > 0.9995f)
            {
                float4 r = math.normalize(math.lerp(av, bv, t));
                return new quaternion(r);
            }

            float halfAngle = math.acos(math.min(cosHalf, 1f)), sinHalf = math.sin(halfAngle);
            float wa = math.sin((1f - t) * halfAngle) / sinHalf, wb = math.sin(t * halfAngle) / sinHalf;
            return new quaternion(av * wa + bv * wb);
        }
    }
}
