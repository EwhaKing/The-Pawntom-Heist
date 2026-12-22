namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 두뇌가 쓰는 난수. 밖에서 주입하므로 테스트에서는 같은 입력에 늘 같은 결과가 나온다.
    /// <para>매 틱 불릴 수 있으므로 구현은 힙 할당을 만들지 않아야 한다.</para>
    /// </summary>
    public interface IEnemyRandom
    {
        /// <summary>0 이상 1 미만의 값.</summary>
        float Next01();
    }

    /// <summary>
    /// 편차가 없는 기본값. 언제나 가운데 값(0.5)을 돌려주므로 "±편차" 계산이 0 이 된다.
    /// 난수를 주입하지 않은 두뇌가 이것을 쓴다.
    /// </summary>
    public sealed class NeutralEnemyRandom : IEnemyRandom
    {
        public static readonly NeutralEnemyRandom Instance = new NeutralEnemyRandom();

        public float Next01()
        {
            return 0.5f;
        }
    }

    /// <summary>씨앗이 같으면 늘 같은 순서로 나오는 난수열(xorshift32). 개체마다 다른 씨앗을 준다.</summary>
    public sealed class EnemyRandomSequence : IEnemyRandom
    {
        private uint _state;

        public EnemyRandomSequence(int seed)
        {
            _state = unchecked((uint)seed);

            // xorshift 는 0 에서 빠져나오지 못한다.
            if (_state == 0u)
            {
                _state = 0x9E3779B9u;
            }
        }

        public float Next01()
        {
            unchecked
            {
                _state ^= _state << 13;
                _state ^= _state >> 17;
                _state ^= _state << 5;
            }

            // 상위 24비트만 쓴다 — float 가수에 딱 맞아 1 로 반올림되지 않는다.
            return (_state >> 8) / 16777216f;
        }
    }
}
