using System;
using System.Collections.Generic;

namespace Pawntom.Stage
{
    /// <summary>천장 덕트 이동 단계. PlayerController 가 [Networked] 로 들고 있어 재시뮬레이션·늦은 참가자도 같은 값을 본다.</summary>
    public enum VentPhase
    {
        /// <summary>덕트와 무관(평소 이동).</summary>
        None = 0,

        /// <summary>입구 아래 벽 꼭대기에서 덕트 입구로 기어 들어가는 중.</summary>
        Climbing = 1,

        /// <summary>덕트 안. 낮은 자세로 기어 다니며 점프·파쿠르는 막는다.</summary>
        InDuct = 2,

        /// <summary>덕트 입구에서 벽 쪽으로 몸을 내리는 중. 끝나면 벽에 매달린 상태가 된다.</summary>
        Dropping = 3,

        /// <summary>바닥에서 벽으로 뛰어 붙는 중. 끝나면 벽에 매달린 상태가 된다.</summary>
        Mounting = 4,
    }

    /// <summary>그릴로 할 수 있는 일.</summary>
    public enum VentUse
    {
        None = 0,

        /// <summary>입구 아래 벽 꼭대기에서 덕트로 들어간다. 키가 아니라 위로 계속 오르는 것으로 한다.</summary>
        Enter = 1,

        /// <summary>덕트에서 입구 아래 벽으로 내려간다.</summary>
        Exit = 2,

        /// <summary>바닥에서 입구 아래 벽에 붙는다.</summary>
        Mount = 3,
    }

    /// <summary>환풍구 사용 판정 결과.</summary>
    public enum VentDecision
    {
        /// <summary>환풍구 입력이 아니다(누른 순간이 아니거나 대상이 없음).</summary>
        None = 0,
        Enter = 1,
        Exit = 2,

        /// <summary>탈 수 없는 캐릭터.</summary>
        DeniedCat = 3,

        /// <summary>사망·이동 중·파쿠르 중·다른 상호작용 직후라 지금은 안 된다.</summary>
        Busy = 4,

        Mount = 5,
    }

    /// <summary>한 틱의 사실. 클라이언트가 보낸 값이 아니라 그 피어의 시뮬레이션 상태로 채운다.</summary>
    public struct VentUseRequest
    {
        /// <summary>이번 틱에 상호작용 키가 새로 눌렸다(누르고 있는 것은 아니다). <see cref="VentUse.Enter"/> 는 위로 오르는 입력.</summary>
        public bool Pressed;

        public VentUse Target;

        /// <summary><see cref="VentAccessRule"/> 이 이 캐릭터를 허용한다.</summary>
        public bool CatAllowed;

        public bool Dead;
        public bool Parkouring;

        /// <summary>같은 누름이 방금 다른 상호작용(아이템 줍기)에 쓰였다.</summary>
        public bool Locked;

        public VentPhase Phase;
    }

    /// <summary>
    /// 천장 덕트 이동 규칙(엔진 비의존): 누름 판정, 그릴 선택 기준, 이동 경로, 도착 자리 후보.
    /// 드나드는 순서는 "벽에 붙기 → 벽타기(PlayerParkour)로 직접 오르기 → 입구로 기어 들어가기"이고 내려올 때는 그 반대다.
    /// 이 규칙이 몸을 옮기는 것은 붙는 순간과 입구를 넘는 순간뿐이다.
    /// 안내 표시(PlayerInteraction)와 틱 판정(PlayerController)이 같은 함수를 쓴다.
    /// </summary>
    public static class VentTravelRule
    {
        /// <summary>벽 앞 서는 점에서 벽 쪽·옆으로 이 거리(m) 안이어야 붙는다. 팔을 뻗어 뛰어 붙을 만한 거리다.</summary>
        public const float MountReach = 0.9f;
        public const float MountHalfWidth = 0.8f;

        /// <summary>서는 점과 발 높이 차이 허용(m). 다른 층·높은 상자 위에서는 붙지 못한다.</summary>
        public const float MountHeightTolerance = 1f;

        /// <summary>벽을 이 각도(도, 수평) 안으로 마주 보고 있어야 붙는다. PlayerParkour 의 벽 잡기와 같은 기준.</summary>
        public const float MountMaxAngle = 55f;

        /// <summary>붙으면서 바닥에서 뛰어오르는 높이(m). 바로 바닥에 닿아 풀리지 않게 한다.</summary>
        public const float MountLift = 0.45f;

        public const float MountSeconds = 0.3f;

        /// <summary>붙는 자리의 좌우 여유(m). 입구 폭(1.1m) 안에 손발이 걸리게 가운데 쪽으로만 조금 모은다.</summary>
        public const float MountSideSlack = 0.2f;

        /// <summary>덕트 바닥에서 이만큼(m) 아래까지 오르면 손이 입구에 닿아 기어 들어간다.</summary>
        public const float MouthReach = 1.1f;

        /// <summary>입구 중심선에서 이만큼(m) 안에 매달려 있어야 입구로 들어간다.</summary>
        public const float MouthHalfWidth = 0.6f;

        /// <summary>덕트에서 나와 매달리는 자리의 깊이(m, 덕트 바닥 기준). 입구에 다시 닿지 않게 <see cref="MouthReach"/> 보다 크다.</summary>
        public const float HangDepth = 1.3f;

        /// <summary>덕트 안쪽 점에서 이 수평 거리(m) 안이면 내려간다. 아래층 바닥에서는 높이 차 때문에 닿지 않는다.</summary>
        public const float ExitRadius = 1f;

        public const float ExitHeightTolerance = 0.8f;

        /// <summary>덕트 바닥에서 이만큼(m) 벗어나면 덕트를 떠난 것으로 본다(텔레포트 등).</summary>
        public const float LeftDuctHeight = 1f;

        /// <summary>얇은 벽을 지나는 짧은 덕트에서는 양쪽 입구가 거의 같은 자리다. 이 거리(m)만큼은 바라보는 쪽 입구를 더 가깝게 본다.</summary>
        public const float ExitLookBias = 0.6f;

        /// <summary>느슨한 판정에 더하는 여유(m, 도).</summary>
        public const float LooseMeters = 0.15f;
        public const float LooseDegrees = 4f;

        private const double RadToDeg = 180.0 / Math.PI;

        // ───────── 판정 ─────────

        /// <summary>키를 누르고 있는 동안에는 처음 한 틱만 참이다.</summary>
        public static bool IsPressEdge(bool isDown, bool wasDown)
        {
            return isDown && !wasDown;
        }

        public static bool IsRiding(VentPhase phase)
        {
            return phase == VentPhase.Climbing || phase == VentPhase.Dropping || phase == VentPhase.Mounting;
        }

        /// <summary>
        /// 덕트 입구를 넘는 중이거나 덕트 안에 있다(입구 아래 벽을 타는 동안은 아니다). 이 동안에는 바닥의 적이 물지 못하고 아이템도 버릴 수 없다.
        /// 물기 판정은 수평 거리와 발 높이만 보므로 덕트 바닥 너머의 대상을 가려내지 못한다.
        /// 덕트에 버린 열쇠는 덕트를 탈 수 있는 캐릭터(기획: 카오스 삼색)만 되찾을 수 있어, 그 플레이어가 죽으면 금고를 열 수 없게 된다.
        /// </summary>
        public static bool IsInsideVent(VentPhase phase)
        {
            return phase == VentPhase.Climbing || phase == VentPhase.InDuct || phase == VentPhase.Dropping;
        }

        /// <summary>
        /// 낮은 자세(작은 충돌체)로 있는 단계. 덕트는 서서 들어갈 수 없는 높이라 올라가기 시작할 때부터 몸을 줄이고,
        /// 내려가기 시작하면 바로 선 키로 되돌린다.
        /// </summary>
        public static bool IsCrawling(VentPhase phase)
        {
            return phase == VentPhase.Climbing || phase == VentPhase.InDuct;
        }

        public static VentDecision Decide(in VentUseRequest request)
        {
            if (!request.Pressed || request.Target == VentUse.None)
            {
                return VentDecision.None;
            }

            // 입구로 들어가는 것만 벽을 타는 중에 한다.
            bool wrongPosture = request.Parkouring != (request.Target == VentUse.Enter);

            if (request.Dead || wrongPosture || request.Locked || IsRiding(request.Phase))
            {
                return VentDecision.Busy;
            }

            // 내려가는 쪽은 캐릭터를 따지지 않는다: 어떤 이유로든 덕트 안에 있는 플레이어가 갇히지 않게.
            if (request.Target == VentUse.Exit)
            {
                return VentDecision.Exit;
            }

            if (!request.CatAllowed)
            {
                return VentDecision.DeniedCat;
            }

            return request.Target == VentUse.Mount ? VentDecision.Mount : VentDecision.Enter;
        }

        public static VentPhase PhaseAfterArrival(VentPhase phase)
        {
            return phase == VentPhase.Climbing ? VentPhase.InDuct : VentPhase.None;
        }

        public static bool HasLeftDuct(float feetY, float ductY)
        {
            return Math.Abs(feetY - ductY) > LeftDuctHeight;
        }

        // ───────── 대상 선택 ─────────

        /// <summary>바닥에서 이 벽에 붙을 수 있는가. 점수는 수평 거리(작을수록 좋다).</summary>
        /// <param name="look">시선 방향. 수평 성분만 본다.</param>
        /// <param name="floorPoint">벽 바로 앞 바닥의 서는 점.</param>
        /// <param name="into">방에서 벽 쪽을 가리키는 수평 단위 벡터.</param>
        /// <param name="loose">
        /// true 면 조금 넓게 본다. 화면 쪽이 "곧 환풍구가 될 수 있는 누름"을 다른 상호작용에 쓰지 않으려고 묻는다.
        /// </param>
        public static bool TryScoreMount(StageVector feet, StageVector look, StageVector floorPoint, StageVector into,
            bool loose, out float score)
        {
            score = float.MaxValue;
            float meters = loose ? LooseMeters : 0f;
            float degrees = loose ? LooseDegrees : 0f;
            Split(feet, floorPoint, into, out float ahead, out float side);

            if (Math.Abs(feet.Y - floorPoint.Y) > MountHeightTolerance + meters ||
                Math.Abs(ahead) > MountReach + meters ||
                Math.Abs(side) > MountHalfWidth + meters ||
                Angle(new StageVector(look.X, 0f, look.Z), into) > MountMaxAngle + degrees)
            {
                return false;
            }

            score = HorizontalDistance(feet, floorPoint);
            return true;
        }

        /// <summary>벽에 매달린 몸이 입구에 손이 닿는 높이까지 올라왔는가.</summary>
        public static bool IsAtMouth(StageVector feet, StageVector floorPoint, StageVector ductPoint, StageVector into)
        {
            Split(feet, floorPoint, into, out float ahead, out float side);
            return feet.Y >= ductPoint.Y - MouthReach && feet.Y <= ductPoint.Y + ExitHeightTolerance &&
                   Math.Abs(side) <= MouthHalfWidth && Math.Abs(ahead) <= MouthHalfWidth;
        }

        /// <summary>바닥에서 붙을 자리(발 위치). 서 있던 좌우 위치를 되도록 지켜 옆으로 끌려가지 않게 한다.</summary>
        public static StageVector MountPoint(StageVector feet, StageVector floorPoint, StageVector into)
        {
            Split(feet, floorPoint, into, out _, out float side);
            side = Math.Max(-MountSideSlack, Math.Min(MountSideSlack, side));
            return new StageVector(floorPoint.X + into.Z * side, floorPoint.Y + MountLift, floorPoint.Z - into.X * side);
        }

        /// <summary>덕트에서 나와 매달릴 자리(발 위치).</summary>
        public static StageVector HangPoint(StageVector floorPoint, StageVector ductPoint)
        {
            return new StageVector(floorPoint.X, ductPoint.Y - HangDepth, floorPoint.Z);
        }

        /// <summary>덕트 안에서 이 그릴 위에 서 있는가. 점수는 수평 거리(작을수록 좋다). 시선은 보지 않는다.</summary>
        public static bool TryScoreExit(StageVector feet, StageVector ductPoint, bool loose, out float score)
        {
            score = float.MaxValue;
            float meters = loose ? LooseMeters : 0f;
            float distance = HorizontalDistance(feet, ductPoint);

            if (distance > ExitRadius + meters || Math.Abs(feet.Y - ductPoint.Y) > ExitHeightTolerance + meters)
            {
                return false;
            }

            score = distance;
            return true;
        }

        /// <summary>
        /// 내려갈 입구를 고르는 점수(작을수록 좋다). 둘 다 닿으면 바라보는 쪽 입구로 나간다.
        /// </summary>
        /// <param name="distance"><see cref="TryScoreExit"/> 의 수평 거리.</param>
        /// <param name="into">그 입구에서 덕트 안쪽을 가리키는 수평 단위 벡터.</param>
        public static float ExitScore(float distance, StageVector look, StageVector into)
        {
            float length = (float)Math.Sqrt(look.X * look.X + look.Z * look.Z);
            float outward = length > 0.0001f ? -(look.X * into.X + look.Z * into.Z) / length : 0f;
            return distance - ExitLookBias * outward;
        }

        // ───────── 이동 경로 ─────────

        // 구간 비율: 벽 앞 세로축으로 모이기 → 오르내리기 → 도착 자리로 벗어나기. 조금씩 겹쳐 끊겨 보이지 않게 한다.
        private const float GatherEnd = 0.3f;
        private const float VerticalStart = 0.2f;
        private const float VerticalEnd = 0.8f;
        private const float SpreadStart = 0.7f;

        /// <summary>진행도 0~1. 시간이 0 이하로 설정돼 있으면 바로 끝난다.</summary>
        public static float Progress(float elapsed, float duration)
        {
            return duration <= 0f ? 1f : Clamp01(elapsed / duration);
        }

        /// <summary>
        /// 입구를 넘는 동안 진행도 <paramref name="t"/> 의 위치. 벽 앞 세로축(<paramref name="axis"/> 의 X·Z)에 있는 동안에만
        /// 높이가 크게 바뀌어 덕트 바닥을 뚫고 지나가지 않는다.
        /// </summary>
        public static StageVector Evaluate(StageVector from, StageVector axis, StageVector to, float t)
        {
            t = Clamp01(t);
            float gather = Smooth(t / GatherEnd);
            float vertical = Smooth((t - VerticalStart) / (VerticalEnd - VerticalStart));
            float spread = Smooth((t - SpreadStart) / (1f - SpreadStart));

            float x = Lerp(Lerp(from.X, axis.X, gather), to.X, spread);
            float z = Lerp(Lerp(from.Z, axis.Z, gather), to.Z, spread);
            return new StageVector(x, Lerp(from.Y, to.Y, vertical), z);
        }

        /// <summary>바닥에서 벽으로 뛰어 붙는 경로. 짧은 거리라 곧게 간다.</summary>
        public static StageVector EvaluateMount(StageVector from, StageVector to, float t)
        {
            float k = Smooth(t);
            return new StageVector(Lerp(from.X, to.X, k), Lerp(from.Y, to.Y, k), Lerp(from.Z, to.Z, k));
        }

        // ───────── 도착 자리 ─────────

        private const float InnerRing = 1f;
        private const float OuterRing = 1.7f;
        private const int RingSize = 8;

        // 덕트는 길쭉하므로 앞뒤(그릴의 앞 방향)를 먼저 본다.
        private static readonly int[] RingAngles = { 0, 180, 90, 270, 45, 315, 135, 225 };

        /// <summary>도착 자리 후보 수. 0 번이 원래 자리, 그다음이 가까운 고리, 먼 고리.</summary>
        public const int LandingCandidateCount = 1 + RingSize * 2;

        /// <summary>후보 자리의 수평 어긋남(그릴 기준: X = 오른쪽, Z = 앞).</summary>
        public static StageVector LandingOffset(int index)
        {
            if (index <= 0 || index >= LandingCandidateCount)
            {
                return default;
            }

            int ringIndex = (index - 1) % RingSize;
            float radius = index <= RingSize ? InnerRing : OuterRing;
            double radians = RingAngles[ringIndex] / RadToDeg;
            return new StageVector((float)Math.Sin(radians) * radius, 0f, (float)Math.Cos(radians) * radius);
        }

        // ───────── 도우미 ─────────

        private static float HorizontalDistance(StageVector a, StageVector b)
        {
            float dx = a.X - b.X;
            float dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// 가장 가까운 입구의 번호. 하나도 없으면 -1. 덕트 안에서 나간(접속 종료) 사람의 소지품을 어느 입구 아래에 둘지 정한다.
        /// </summary>
        /// <param name="feet">덕트 안의 발 위치.</param>
        /// <param name="ductPoints">입구마다 바로 안쪽 덕트 바닥의 점.</param>
        public static int NearestMouth(StageVector feet, IReadOnlyList<StageVector> ductPoints)
        {
            int best = -1;
            float bestSqr = float.MaxValue;

            for (int i = 0; i < ductPoints.Count; i++)
            {
                float sqr = StageVector.SqrDistance(feet, ductPoints[i]);

                if (sqr < bestSqr)
                {
                    best = i;
                    bestSqr = sqr;
                }
            }

            return best;
        }

        /// <summary>서는 점 기준의 앞(벽 쪽으로 남은 거리)·오른쪽 거리.</summary>
        private static void Split(StageVector feet, StageVector floorPoint, StageVector into, out float ahead, out float side)
        {
            float dx = feet.X - floorPoint.X;
            float dz = feet.Z - floorPoint.Z;
            ahead = -(dx * into.X + dz * into.Z);
            side = dx * into.Z - dz * into.X;
        }

        private static float Angle(StageVector a, StageVector b)
        {
            double lengths = Math.Sqrt((double)(a.X * a.X + a.Y * a.Y + a.Z * a.Z) * (b.X * b.X + b.Y * b.Y + b.Z * b.Z));

            if (lengths < 1e-6)
            {
                return 180f;
            }

            double cos = (a.X * b.X + a.Y * b.Y + a.Z * b.Z) / lengths;
            return (float)(Math.Acos(Math.Max(-1.0, Math.Min(1.0, cos))) * RadToDeg);
        }

        private static float Clamp01(float value)
        {
            return value <= 0f ? 0f : value >= 1f ? 1f : value;
        }

        private static float Smooth(float value)
        {
            float t = Clamp01(value);
            return t * t * (3f - 2f * t);
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }
    }
}
