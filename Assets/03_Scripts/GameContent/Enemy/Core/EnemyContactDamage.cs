using System.Collections.Generic;
using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>공격 중인 적 한 마리. 위치와 그 개체의 공격 수치.</summary>
    public struct EnemyAttacker
    {
        public Vector3 Position;
        public float Range;
        public float Damage;
        public float CooldownSeconds;

        /// <summary><see cref="Position"/> 아래로 몸이 이어지는 길이(m). 큰 적은 기준점이 높아 발치의 플레이어까지 재려면 필요하다.</summary>
        public float BodyBelow;

        public EnemyAttacker(Vector3 position, float range, float damage, float cooldownSeconds, float bodyBelow = 0f)
        {
            BodyBelow = Mathf.Max(0f, bodyBelow);
            Position = position;
            Range = range;
            Damage = damage;
            CooldownSeconds = cooldownSeconds;
        }
    }

    /// <summary>
    /// 플레이어 한 명이 적에게 닿아 받는 피해 판정. 플레이어마다 하나씩 둔다(공격 간격이 플레이어 기준이다).
    /// <para>
    /// 닿은 순간 바로 한 번 물고, 그 뒤 <see cref="EnemyAttacker.CooldownSeconds"/> 동안은 다시 물지 않는다.
    /// 여러 마리가 동시에 닿아도 한 번에 한 마리 몫만 깎는다 — 겹친 개 무리에 순식간에 녹지 않도록.
    /// </para>
    /// </summary>
    public sealed class EnemyContactDamage
    {
        /// <summary>플레이어가 적의 몸에서 위아래로 이만큼(m) 넘게 떨어져 있으면 닿지 않은 것으로 본다(상자 위로 피함).</summary>
        public const float DefaultVerticalTolerance = 1f;

        private readonly float _verticalTolerance;
        private float _cooldownRemaining;
        private int _lastAttackerIndex = -1;

        /// <param name="verticalTolerance">적의 몸(발~기준점)에서 위아래로 이만큼 떨어져 있으면 닿지 않은 것으로 본다(상자 위로 피했을 때).</param>
        public EnemyContactDamage(float verticalTolerance = DefaultVerticalTolerance)
        {
            _verticalTolerance = Mathf.Max(0f, verticalTolerance);
        }

        public float CooldownRemaining
        {
            get { return _cooldownRemaining; }
        }

        /// <summary>가장 최근에 문 적이 <c>attackers</c> 목록에서 몇 번째였는지. 아직 문 적이 없으면 -1.</summary>
        public int LastAttackerIndex
        {
            get { return _lastAttackerIndex; }
        }

        /// <returns>이번 틱에 깎을 체력. 물지 않았으면 0.</returns>
        public float Tick(float deltaTime, Vector3 player, IReadOnlyList<EnemyAttacker> attackers)
        {
            if (_cooldownRemaining > 0f)
            {
                _cooldownRemaining = Mathf.Max(0f, _cooldownRemaining - Mathf.Max(0f, deltaTime));

                if (_cooldownRemaining > 0f)
                {
                    return 0f;
                }
            }

            if (attackers == null)
            {
                return 0f;
            }

            int nearest = -1;
            float nearestSqr = float.MaxValue;

            for (int i = 0; i < attackers.Count; i++)
            {
                EnemyAttacker attacker = attackers[i];

                float sqr;

                if (attacker.Damage > 0f && IsWithinReach(attacker, player, _verticalTolerance, out sqr) && sqr < nearestSqr)
                {
                    nearest = i;
                    nearestSqr = sqr;
                }
            }

            if (nearest < 0)
            {
                return 0f;
            }

            _cooldownRemaining = attackers[nearest].CooldownSeconds;
            _lastAttackerIndex = nearest;
            return attackers[nearest].Damage;
        }

        /// <summary>
        /// 적의 입이 플레이어에게 닿는 거리인가(수평 거리 + 세로 허용치).
        /// 실제 피해(PlayerData)와 물기 동작(EnemyAnimationView)이 함께 쓰는 단 하나의 기준이다.
        /// </summary>
        /// <param name="sqrDistance">수평 거리의 제곱. 여러 적 중 가장 가까운 쪽을 고를 때 쓴다.</param>
        public static bool IsWithinReach(in EnemyAttacker attacker, Vector3 player, float verticalTolerance, out float sqrDistance)
        {
            float dx = attacker.Position.x - player.x;
            float dz = attacker.Position.z - player.z;
            sqrDistance = dx * dx + dz * dz;

            return sqrDistance <= attacker.Range * attacker.Range
                && VerticalGap(attacker, player.y) <= verticalTolerance;
        }

        /// <summary>플레이어 높이와 적의 몸(발~기준점) 사이의 세로 거리. 그 구간 안이면 0.</summary>
        private static float VerticalGap(in EnemyAttacker attacker, float playerY)
        {
            float top = attacker.Position.y;
            float bottom = top - attacker.BodyBelow;
            return playerY > top ? playerY - top : playerY < bottom ? bottom - playerY : 0f;
        }
    }
}
