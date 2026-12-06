using System;

namespace Pawntom.Stage
{
    /// <summary>해킹 미니게임 입력 하나를 판정한 결과.</summary>
    public enum MinigameInputResult
    {
        /// <summary>이 미니게임과 무관한 입력이거나 이미 끝났다.</summary>
        Ignored,

        /// <summary>맞는 입력. 진행했지만 아직 끝나지 않았다.</summary>
        Advanced,

        /// <summary>틀린 입력. 규칙에 따라 진행이 되돌아갔다.</summary>
        Mistake,

        /// <summary>이 입력으로 성공 조건을 채웠다.</summary>
        Completed
    }

    /// <summary>
    /// 커맨드 오버라이드(GAME_DESIGN §3.5): 화면에 나열된 방향을 왼쪽부터 순서대로 입력한다.
    /// 틀리면 처음 칸으로 돌아간다. 방향은 호출하는 쪽이 정한 정수(예: KeyCode 값)로 다룬다.
    /// </summary>
    public sealed class CommandSequenceRule
    {
        private readonly int[] _sequence;

        public CommandSequenceRule(int[] sequence)
        {
            if (sequence == null || sequence.Length == 0)
            {
                throw new ArgumentException("시퀀스는 1칸 이상이어야 합니다.", nameof(sequence));
            }

            _sequence = (int[])sequence.Clone();
        }

        public int Length
        {
            get { return _sequence.Length; }
        }

        /// <summary>지금 맞춰야 하는 칸. 끝나면 <see cref="Length"/>.</summary>
        public int CurrentIndex { get; private set; }

        /// <summary>틀려서 처음으로 돌아간 횟수. 화면이 오답 연출을 띄울 때 변화를 감지한다.</summary>
        public int MistakeCount { get; private set; }

        public bool IsComplete
        {
            get { return CurrentIndex >= _sequence.Length; }
        }

        public float Progress
        {
            get { return (float)CurrentIndex / _sequence.Length; }
        }

        public int StepAt(int index)
        {
            return _sequence[index];
        }

        /// <summary>방향 하나를 입력한다.</summary>
        public MinigameInputResult Press(int step)
        {
            if (IsComplete)
            {
                return MinigameInputResult.Ignored;
            }

            if (step != _sequence[CurrentIndex])
            {
                CurrentIndex = 0;
                MistakeCount++;
                return MinigameInputResult.Mistake;
            }

            CurrentIndex++;
            return IsComplete ? MinigameInputResult.Completed : MinigameInputResult.Advanced;
        }

        /// <summary>화면의 칸을 직접 눌렀다(마우스 입력). 지금 칸이 아니면 틀린 것으로 본다.</summary>
        public MinigameInputResult PressSlot(int slot)
        {
            if (IsComplete || slot < 0 || slot >= _sequence.Length)
            {
                return MinigameInputResult.Ignored;
            }

            if (slot != CurrentIndex)
            {
                CurrentIndex = 0;
                MistakeCount++;
                return MinigameInputResult.Mistake;
            }

            return Press(_sequence[slot]);
        }
    }

    /// <summary>
    /// 시그널 디바이드(GAME_DESIGN §3.5): 정해진 두 키를 번갈아 눌러 게이지를 채운다.
    /// 같은 키를 연달아 누르면 감점, 가만히 있으면 초당 감소. 가득 차면 성공.
    /// </summary>
    public sealed class SignalDivideRule
    {
        public const int NoKey = int.MinValue;

        private readonly float _increasePerPress;
        private readonly float _penaltyPerSamePress;
        private readonly float _decreasePerSecond;

        public SignalDivideRule(int firstKey, int secondKey, float maxGauge, float increasePerPress, float penaltyPerSamePress, float decreasePerSecond)
        {
            if (firstKey == secondKey)
            {
                throw new ArgumentException("두 키는 서로 달라야 합니다.");
            }

            if (maxGauge <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(maxGauge));
            }

            FirstKey = firstKey;
            SecondKey = secondKey;
            MaxGauge = maxGauge;
            _increasePerPress = Math.Max(0f, increasePerPress);
            _penaltyPerSamePress = Math.Max(0f, penaltyPerSamePress);
            _decreasePerSecond = Math.Max(0f, decreasePerSecond);
            LastAcceptedKey = NoKey;
            LastRejectedKey = NoKey;
        }

        public int FirstKey { get; private set; }
        public int SecondKey { get; private set; }
        public float MaxGauge { get; private set; }
        public float Gauge { get; private set; }

        /// <summary>마지막으로 게이지를 올린 키. 다음에는 다른 키를 눌러야 한다.</summary>
        public int LastAcceptedKey { get; private set; }

        /// <summary>마지막으로 감점된(연속으로 누른) 키.</summary>
        public int LastRejectedKey { get; private set; }

        public int AcceptedCount { get; private set; }
        public int RejectedCount { get; private set; }

        public bool IsComplete
        {
            get { return Gauge >= MaxGauge; }
        }

        public float Progress
        {
            get { return Gauge / MaxGauge; }
        }

        public MinigameInputResult Press(int key)
        {
            if (IsComplete || (key != FirstKey && key != SecondKey))
            {
                return MinigameInputResult.Ignored;
            }

            if (key == LastAcceptedKey)
            {
                LastRejectedKey = key;
                RejectedCount++;
                Gauge = Math.Max(0f, Gauge - _penaltyPerSamePress);
                return MinigameInputResult.Mistake;
            }

            LastAcceptedKey = key;
            AcceptedCount++;
            Gauge = Math.Min(MaxGauge, Gauge + _increasePerPress);
            return IsComplete ? MinigameInputResult.Completed : MinigameInputResult.Advanced;
        }

        /// <summary>시간이 흘러 게이지가 줄어든다. 성공한 뒤에는 줄지 않는다.</summary>
        public void Tick(float deltaSeconds)
        {
            if (IsComplete || deltaSeconds <= 0f)
            {
                return;
            }

            Gauge = Math.Max(0f, Gauge - _decreasePerSecond * deltaSeconds);
        }
    }

    /// <summary>
    /// 디지털 게이지 싱크(GAME_DESIGN §3.5): 회전하는 바늘이 성공 구간 안에 있을 때 누른다.
    /// 각도는 위쪽 0도에서 시계 방향으로 잰다.
    /// </summary>
    public static class DialSyncRule
    {
        /// <summary>바늘을 돌린다. 결과는 항상 [0, 360).</summary>
        public static float Advance(float angle, float degreesPerSecond, float deltaSeconds)
        {
            return Wrap(angle + degreesPerSecond * deltaSeconds);
        }

        /// <summary>바늘이 성공 구간(중심 각도 ± 폭/2, 경계 포함) 안에 있는가.</summary>
        public static bool IsInside(float needleAngle, float zoneCenterAngle, float zoneWidth)
        {
            return Math.Abs(DeltaAngle(needleAngle, zoneCenterAngle)) <= zoneWidth * 0.5f;
        }

        /// <summary>두 각도의 가장 짧은 차이 (-180, 180].</summary>
        public static float DeltaAngle(float from, float to)
        {
            float delta = Wrap(to - from);
            return delta > 180f ? delta - 360f : delta;
        }

        private static float Wrap(float angle)
        {
            float wrapped = angle % 360f;
            return wrapped < 0f ? wrapped + 360f : wrapped;
        }
    }
}
