namespace Pawntom.Stage
{
    /// <summary>
    /// 같은 소리의 변주를 고른다. 방금 낸 것은 다시 고르지 않아서 발소리나 타격음이 기계처럼 되풀이되지 않는다.
    /// </summary>
    public struct SoundShuffle
    {
        private int _last; // 마지막에 낸 번호 + 1 (0 = 아직 없음)

        /// <param name="count">변주 개수</param>
        /// <param name="roll">0 이상 1 미만의 난수</param>
        /// <returns>고른 번호. 변주가 없으면 -1</returns>
        public int Next(int count, float roll)
        {
            if (count <= 0)
            {
                return -1;
            }

            if (count == 1)
            {
                _last = 1;
                return 0;
            }

            bool hasLast = _last > 0 && _last <= count;
            int choices = hasLast ? count - 1 : count;
            int pick = (int)(roll * choices);

            if (pick < 0)
            {
                pick = 0;
            }
            else if (pick >= choices)
            {
                pick = choices - 1;
            }

            if (hasLast && pick >= _last - 1)
            {
                pick++;
            }

            _last = pick + 1;
            return pick;
        }
    }
}
