import json
import math
import sys
from pathlib import Path

root = Path(sys.argv[1])
host = json.loads((root / 'host.json').read_text(encoding='utf-8-sig'))
expected = host['expectedPlayers']
reports = [host] + [json.loads((root / f'client{i}.json').read_text(encoding='utf-8-sig')) for i in range(1, expected)]
errors = []
max_position_error = 0.0
max_stamina_error = 0.0
reference = {p['playerId']: p for p in host['mapPlayers']}
for report in reports:
    if report['phase'] != 'passed':
        errors.append(f"{report['peer']}: phase={report['phase']} {report['error']}")
    if len(report['mapPlayers']) != expected:
        errors.append(f"{report['peer']}: avatar count differs")
    for player in report['mapPlayers']:
        other = reference.get(player['playerId'])
        if other is None:
            errors.append(f"{report['peer']}: unknown player ID")
            continue
        distance = math.sqrt(sum((player['position'][axis] - other['position'][axis]) ** 2 for axis in ('x','y','z')))
        max_position_error = max(max_position_error, distance)
        max_stamina_error = max(max_stamina_error, abs(player['stamina'] - other['stamina']))
        if player['cat'] != other['cat'] or player['parkourMode'] != other['parkourMode']:
            errors.append(f"{report['peer']}: cat/parkour snapshot differs")
    for field in ('outcome','baseTotal','finalTotal','spawned','alive','bonus','resultRows','runnerCleared'):
        if report[field] != host[field]:
            errors.append(f"{report['peer']}: {field} differs from host")
if max_position_error > 0.1:
    errors.append('Position disagreement exceeds 0.1m')
if max_stamina_error > 0.1:
    errors.append('Stamina disagreement exceeds 0.1')
summary = {
    'players': expected, 'room': host['room'], 'passed': not errors,
    'peers': [r['peer'] for r in reports],
    'outcome': host['outcome'], 'baseTotal': host['baseTotal'], 'finalTotal': host['finalTotal'],
    'spawned': host['spawned'], 'alive': host['alive'], 'bonus': host['bonus'],
    'allRunnersCleared': all(r['runnerCleared'] for r in reports),
    'maxPositionDifferenceMeters': max_position_error, 'maxStaminaDifference': max_stamina_error,
    'errors': errors,
    'limits': 'Assisted integration test, not manual gameplay. Static parkour mode snapshot only; parkour actions and full minigame input not tested.'
}
(root / 'summary.json').write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps(summary, ensure_ascii=False, indent=2))
sys.exit(0 if summary['passed'] else 1)
