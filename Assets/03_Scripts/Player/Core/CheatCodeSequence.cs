namespace Pawntom.Player.Core
{
    /// <summary>
    /// 치트 키 시퀀스 감지(순수 C#). 키는 글자 위치(물리 키) 기준의 대문자 A~Z 로 넣는다 — 입력기(IME)가 한글이든
    /// 영문이든 같은 물리 키는 같은 글자다. 기본 시퀀스 "CLXM" 은 두벌식 자판에서 "치트"(ㅊ=C, ㅣ=L, ㅌ=X, ㅡ=M)다.
    ///
    /// 규칙: 시퀀스 밖의 키를 누르거나 키 사이가 <see cref="MaxGapSeconds"/> 보다 벌어지면 처음부터 다시 센다.
    /// 틀린 키가 시퀀스의 첫 글자면 그 키부터 다시 센다("CCLXM" 도 성공). 다 맞으면 한 번 true 를 돌려주고 처음으로.
    /// </summary>
    public sealed class CheatCodeSequence
    {
        /// <summary>한글 자판 "치트".</summary>
        public const string DefaultCode = "CLXM";

        /// <summary>기본 키 간격 한도(초). 이보다 늦게 이어 치면 처음부터.</summary>
        public const float DefaultMaxGapSeconds = 1.5f;

        /// <summary>시퀀스에 들어갈 수 없는 키(Shift·방향키·숫자 등)를 나타내는 값.</summary>
        public const char OtherKey = '\0';

        private readonly string _code;
        private int _matched;
        private float _lastTime;

        public CheatCodeSequence(string code = DefaultCode, float maxGapSeconds = DefaultMaxGapSeconds)
        {
            _code = string.IsNullOrEmpty(code) ? DefaultCode : code.ToUpperInvariant();
            MaxGapSeconds = maxGapSeconds > 0f ? maxGapSeconds : DefaultMaxGapSeconds;
        }

        public float MaxGapSeconds { get; }

        /// <summary>지금까지 맞춘 글자 수(0 ~ 길이-1).</summary>
        public int Matched => _matched;

        /// <summary>
        /// 눌린 키 하나를 넣는다. key 는 'A'~'Z'(소문자도 받는다) 또는 <see cref="OtherKey"/>, time 은 초(단조 증가).
        /// 이 키로 시퀀스가 완성되면 true.
        /// </summary>
        public bool Feed(char key, float time)
        {
            if (_matched > 0 && time - _lastTime > MaxGapSeconds)
            {
                _matched = 0;
            }

            _lastTime = time;
            char upper = char.ToUpperInvariant(key);

            if (upper != OtherKey && upper == _code[_matched])
            {
                _matched++;

                if (_matched == _code.Length)
                {
                    _matched = 0;
                    return true;
                }

                return false;
            }

            // 틀렸다. 그 키가 첫 글자면 거기서부터 다시(이 경로는 _matched > 0 일 때만 온다: 시퀀스 길이 2 이상).
            _matched = upper != OtherKey && upper == _code[0] ? 1 : 0;
            return false;
        }

        public void Reset()
        {
            _matched = 0;
        }
    }

    /// <summary>
    /// 치트가 켜졌을 때의 효과(순수 C#). 상태 권한(호스트)과 입력 권한(예측) 양쪽이 같은 [Networked] 플래그로 이 값을 읽는다.
    /// </summary>
    public static class CheatModifiers
    {
        /// <summary>치트 중 이동 속도 배율.</summary>
        public const float MoveSpeedFactor = 3f;

        /// <summary>치트 중 금고 열쇠를 받는 키(물리 키 위치).</summary>
        public const char VaultKeyLetter = 'K';

        public static float MoveSpeedMultiplier(bool cheatEnabled)
        {
            return cheatEnabled ? MoveSpeedFactor : 1f;
        }

        /// <summary>피해를 받는가(치트 중에는 무적).</summary>
        public static bool TakesDamage(bool cheatEnabled)
        {
            return !cheatEnabled;
        }

        /// <summary>스태미나가 줄어드는가(치트 중에는 무한).</summary>
        public static bool ConsumesStamina(bool cheatEnabled)
        {
            return !cheatEnabled;
        }

        /// <summary>금고 열쇠를 바로 받을 수 있는가(치트 중이고 살아 있을 때만).</summary>
        public static bool CanSummonVaultKey(bool cheatEnabled, bool isDead)
        {
            return cheatEnabled && !isDead;
        }
    }
}
