// Run with node --test tests/demo.test.cjs. No dependencies or real working copies.
const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const path = require('node:path')
const vm = require('node:vm')

const html = fs.readFileSync(path.join(__dirname, '../demo/index.html'), 'utf8')
const model = html.match(/<script id="model">([\s\S]*?)<\/script>/)[1]
const {keyOf, preview, simulateMove, logicalSize} = vm.runInNewContext(
  model + '\n;({keyOf, preview, simulateMove, logicalSize})'
)
const original = Object.freeze({present:true, verified:true, mib:2560, rev:'72ab38c', purpose:'test'})

test('equivalent HTTPS, SSH URI, SCP and owner/repo inputs must resolve identically', () => {
  for (const [remote, expected] of [
    ['https://github.com/EXAMPLE-LAB/PaperGrid.git', 'example-lab/papergrid'],
    ['https://github.com/Example-Lab/papergrid.git/', 'example-lab/papergrid'],
    ['https://github.com/another/kit.v2', 'another/kit.v2'],
    ['https://example.org/EXAMPLE-LAB/PaperGrid.git', null]
  ]) {
    const {host, pathname} = new URL(remote)
    const ssh = new URL('ssh://' + host + pathname)
    ssh.username = 'git'
    const scpStyle = ssh.href.slice('ssh://'.length).replace('/', ':')
    for (const input of [remote, ssh.href, scpStyle]) assert.equal(keyOf(input), expected, input)
  }
  assert.equal(keyOf(' example-lab/papergrid '), 'example-lab/papergrid')
  assert.notEqual(keyOf('someone-else/papergrid'), keyOf('example-lab/papergrid'))
})
test('reject ambiguous paths, embedded user info and non-GitHub hosts', () => {
  for (const username of ['sample', 'git']) {
    const authenticated = new URL('https://github.com/sample/demo')
    authenticated.username = username
    assert.equal(keyOf(authenticated.href), null, 'HTTPS must not include user info')
  }
  for (const input of ['https://github.com.example.org/sample/demo',
    'sample/demo/pull/1', 'sample/../demo',
    'sample/..', 'sample/demo?ref=main', 'sample/demo#readme', 'sample/%2fdemo',
    'sample/.git', 'sample/demo.git.git', 'https://github.com/']) {
    assert.equal(keyOf(input), null, input)
  }
})
test('a simulated move changes the indexed size while keeping the record', () => {
  const moved = simulateMove(original)
  const another = {...original, mib:1536, risk:true}
  assert.equal(logicalSize([original, another]), 4096)
  assert.equal(logicalSize([moved, another]), 1536)
  assert.equal(preview(moved), 'missing')
  assert.equal(moved.rev, original.rev)
  assert.equal(moved.purpose, original.purpose)
  assert.equal(simulateMove(moved), moved)
})
test('a known local edit blocks movement even when other evidence is absent', () => {
  for (const verified of [true, false]) {
    const item = {...original, verified, risk:true}
    assert.equal(preview(item), 'blocked')
    assert.equal(simulateMove(item), item)
  }
})
test('unverified state never qualifies for the simulation', () => {
  const item = {...original, verified:false}
  assert.equal(preview(item), 'unknown')
  assert.equal(simulateMove(item), item)
})
