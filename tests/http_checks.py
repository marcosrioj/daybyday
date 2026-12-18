"""Runs only against the test instance, using a per-run CA."""
import http.client
import json
import os
from pathlib import Path
import ssl
import sys
import time
import uuid
from http.cookies import SimpleCookie

root = Path(os.environ['tmp'])
origin = 'https://localhost:7443'
tls = ssl.create_default_context(cafile=root / 'ca.crt')
phrase = 'DBD-SYNTHETIC 12 Zebra ! temporary'
cookies = {}
csrf = ''


def call(path, body=None, status=200, *, method=None, anon=False, extra=None, bearer=None):
    headers = {'Origin': origin, 'Content-Type': 'application/json', 'X-CSRF': csrf}
    if not anon:
        headers['Cookie'] = '; '.join(f'{name}={value}' for name, value in cookies.items())
    if bearer:
        headers.update(Authorization='Bearer ' + bearer, Accept='application/json, text/event-stream')
        headers['MCP-Protocol-Version'] = '2025-11-25'
    headers.update(extra or {})
    c = http.client.HTTPSConnection('localhost', 7443, context=tls, timeout=15)
    c.request(method or ('GET' if body is None else 'POST'), '/api/' + path,
              None if body is None else json.dumps(body), headers)
    r = c.getresponse()
    if not anon:
        for k, v in r.getheaders():
            if k.lower() == 'set-cookie':
                for name, item in SimpleCookie(v).items():
                    assert item['secure'] and item['httponly']
                    cookies[name] = item.value
    data = r.read().decode()
    c.close()
    assert r.status == status, (path, r.status, status, data[:160] if r.status >= 400 else '')
    if status >= 400:
        error = json.loads(data)
        assert set(error) == {'errorCode', 'messageError', 'data'}
        assert error['errorCode'] == error['messageError'] and error['errorCode']
        assert uuid.UUID(error['data']['correlation'])
        assert 'DBD-SYNTHETIC' not in data
        return None
    if data.startswith('event:') or data.startswith('data:'):
        data = next(line[5:] for line in data.splitlines() if line.startswith('data:'))
    return json.loads(data) if data and status < 400 else None


def session():
    global csrf
    state = call('session')
    csrf = state['csrf']
    return state


def rpc(name, params, token, status=200):
    return call('mcp', dict(jsonrpc='2.0', id=1, method=name, params=params), status, anon=True, bearer=token)


first = sys.argv[1] == 'first'
recovered = sys.argv[1] == 'recovered'
assert not session()['unlocked']
call('planning/tasks', status=401)
call('session', extra={'Host': 'evil.example'}, status=403)
call('session', extra={'Origin': 'https://evil.example'}, status=403)
call('session/unlock', {}, 403, extra={'X-CSRF': 'wrong'})
if recovered:
    call('session/unlock', dict(passphrase=(root/'recovered-phrase').read_text().strip()))
    assert session()['unlocked']
    assert any(x['priority']==2 and 'DBD-SYNTHETIC' in x['title'] for x in call('planning/tasks'))
    assert all(r['paused'] for r in call('automation/routines'))
    assert all(r['status'] in ['completed','cancelled','failed','rejected'] for r in call('automation/runs'))
    assert not call('muse')['enabled']
    print('Restored content through new owner session, no old jobs OK')
    sys.exit()
if first:
    call('session/setup', dict(bootstrap=(root/'bootstrap').read_text(), passphrase=phrase,
                               recoveryKey=(root/'kit/key').read_text().strip()))
else:
    call('session/unlock', dict(passphrase=phrase))
assert session()['unlocked']
call('planning/tasks', status=401, anon=True)
tasks = 'planning/tasks'
if first:
    item = dict(id=str(uuid.uuid4()), title='DBD-SYNTHETIC <script>bad()</script>', dueDate='2020-01-01')
    call(tasks, {**item, 'unknown': True}, 400)
    call(tasks, {**item, 'version': 1}, 422)
    call(tasks + '?limit=201', status=422)
    call(tasks + '/' + item['id'], {**item, 'version': 1}, 404, method='PUT')
    assert call(tasks, item, 201) == call(tasks, item, 201)
    assert len(call(tasks)) == 1
    row = call(tasks)[0]
    row.update(priority=2)
    url = tasks + '/' + row['id']
    call(url, row, method='PUT')
    call(url, row, 409, method='PUT')
    assert call(url+'/history')[0]['priority'] == 0
    assert call('planning/today')['overdue'] == 1
    assert call('operations/backups', {}, 202)
    assert call('operations/backups')['items'][0]['status'] == 'queued'
    print('HTTPS, CSRF, isolation, idempotency, history, optimistic concurrency OK')
else:
    assert call(tasks)[0]['priority'] == 2
    assert call('planning/today')['overdue'] == 1
    schema = call('openapi/v1.json')
    paths = schema['paths']
    for uri, verb, contract in [
        ('/api/planning/tasks', 'post', 'TaskItemCreateRequestDto'),
        ('/api/planning/tasks/{id}', 'put', 'TaskItemUpdateRequestDto'),
        ('/api/automation/routines', 'post', 'RoutineCreateRequestDto'),
        ('/api/automation/routines/{id}', 'put', 'RoutineUpdateRequestDto'),
    ]:
        request = paths[uri][verb]['requestBody']['content']['application/json']['schema']
        assert request['$ref'] == '#/components/schemas/' + contract
    if os.environ.get('DAY_EXPORT_SCHEMA'):
        Path(os.environ['DAY_EXPORT_SCHEMA']).write_text(json.dumps(schema, indent=2, sort_keys=True)+'\n')
    token = call('muse', dict(passphrase=phrase, enabled=True))
    assert isinstance(token, str) and len(token) == 64
    init = rpc('initialize', dict(protocolVersion='2025-11-25', capabilities={}, clientInfo=dict(name='fixture', version='1')), token)
    assert 'result' in init
    assert [t['name'] for t in rpc('tools/list', {}, token)['result']['tools']] == ['today_get']
    assert 'overdue' in json.dumps(rpc('tools/call', dict(name='today_get', arguments={}), token))
    rpc(123, {}, token, 400)
    rpc('tools/call', False, token, 400)
    rpc('tools/call', dict(name='today_get', arguments={'confirmed': True}), token, 422)
    resources = rpc('resources/list', {}, token)['result']['resources']
    assert 'overdue' in json.dumps(rpc('resources/read', dict(uri=resources[0]['uri']), token))
    assert call('muse', dict(passphrase=phrase, enabled=False)) == ''
    rpc('tools/list', {}, token, 401)
    print('Restart, unlock, MCP discovery, read and revocation OK')
    auto = 'automation/'
    routines = call(auto+'routines')
    assert len(routines)==3 and all(r['paused'] for r in routines)
    assert len(call(auto+'preview',dict(cron='0 8 * * *',zone='America/Vancouver')))==5
    call(auto+'preview',dict(cron='invalid',zone='UTC'),422)
    def run(kind, simulate):
        routine = next(x for x in routines if x['kind']==kind)
        key = str(uuid.uuid4())
        for _ in range(2):
            assert call(auto+'routines/'+routine['id']+'/run',dict(id=key,simulate=simulate),202)==key
        for i in range(30):
            found=[r for r in call(auto+'runs') if r['id']==key]
            assert len(found)==1
            if found[0]['status'] not in ('queued','waiting_for_unlock'):
                return found[0]
            time.sleep(.4)
        raise RuntimeError((kind,(root/'app.log').read_text()[-300:]))
    assert run('plan',True)['status']=='completed'
    assert run('weekly',True)['status']=='completed'
    assert len(call(tasks))==1
    review=run('review',False)
    assert review['status']=='waiting_for_approval'
    approve = auto+'runs/'+review['id']+'/approve'
    call(approve,{})
    call(approve,{},409)
    assert call(tasks)[0]['dueDate']!='2020-01-01'
    assert run('weekly',False)['status']=='completed'
    assert len([r for r in call(tasks) if r['kind']=='note'])==1
    print('Simulation, review, approval, replay, one weekly note OK')
    call('session/change',dict(passphrase=phrase,newPassphrase=phrase+' abc',idleMinutes=3))
    assert not session()['unlocked']
    call('session/unlock',dict(passphrase=phrase+' abc'))
    assert session()['idleMinutes']==3
    call('session/change',dict(passphrase=phrase+' abc',newPassphrase=phrase,idleMinutes=5))
    session()
    call('session/unlock',dict(passphrase=phrase))
    session()
    routine=next(r for r in routines if r['kind']=='plan')
    # Leave time to lock before the next minute on slower CI hosts.
    remaining = 60 - time.time() % 60
    if remaining < 5:
        time.sleep(remaining + .1)
    routine.update(paused=False,cron="* * * * *")
    url=auto+'routines/'+routine['id']
    call(url,routine,method='PUT')
    call(url,routine,status=409,method='PUT')
    call('session/lock', {})
    call(tasks, status=401)
    # Real scheduler tick while no browser or principal is authorized.
    import subprocess
    for _ in range(72):
        pending=subprocess.check_output(['psql','-XAtqw','-c',
            "select count(*) from automation.runs where status='waiting_for_unlock'"]).strip()
        if pending==b'1':
            break
        time.sleep(1)
    else:
        raise RuntimeError('missed locked tick')
    call('session/unlock',dict(passphrase=phrase))
    session()
    for _ in range(15):
        rows=call(auto+'runs')
        if rows[0]['status']=='completed':
            break
        time.sleep(.5)
    assert rows[0]['status']=='completed'
    routine=next(r for r in call(auto+'routines') if r['kind']=='plan')
    routine.update(paused=True)
    call(url,routine,method='PUT')
    call('session/lock',{})
    print('Locked scheduler tick and resume OK')
