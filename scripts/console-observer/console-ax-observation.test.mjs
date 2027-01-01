import test from 'node:test';
import assert from 'node:assert/strict';
import { classifyConsoleObservation, parseConsoleSource, consolePromptEquals } from './console-ax-observation.mjs';

const line = prompt => `WYU world console | previous output | > ${prompt}▏`;
const observe = (tree, ...rest) => classifyConsoleObservation({ title: rest.length > 1 ? rest[1] : 'Worlds Yet Unseen',
  tree, documentText: rest.length > 0 ? rest[0] : tree });
const hud = 'Seed 42 / gen 1; F1 diagnostics; F3 console; Frame 16 ms /';

test('genuine absence requires two available AX sources, never the main-window title', () => {
  assert.equal(observe(hud).status, 'Absent');
  for (const [tree, doc] of [[undefined, undefined], [hud, undefined], ['', hud], [null, hud]]) {
    const result = observe(tree, doc);
    assert.equal(result.status, 'Unavailable');
    assert.equal(result.consoleAbsent, false);
    assert.equal(result.inputEligible, false);
  }
});

test('identical duplicates preserve exact prompt without choosing an expected source', () => {
  const result = observe(`${line('audio mu')}\n${line('audio mu')}`, line('audio mu'));
  assert.equal(result.status, 'Consistent');
  assert.equal(result.sources[1].prompts.length, 2);
  assert.equal(consolePromptEquals(result, 'audio mu'), true);
  assert.equal(consolePromptEquals(result, 'audio mut'), false);
  assert.equal(result.consoleAbsent, false);
});

test('cross-source conflicts, source omissions and title conflicts fail closed', () => {
  for (const result of [observe(line('audio mu'), line('audio mut')),
    observe(line(''), hud), observe(hud, line('')),
    observe(line('audio mu'), line('audio mu'), line('audio mut')),
    observe(hud, hud, line(''))]) {
    assert.equal(result.status, 'Conflict');
    assert.equal(result.inputEligible, false);
    assert.equal(result.consoleAbsent, false);
    assert.equal(consolePromptEquals(result, 'audio mu'), false);
  }
});

test('stale HUD plus conflicting console prompts cannot authorize world inputs', () => {
  const result = observe(`${hud}\n${line('audio mu')}\n${line('audio mut')}`);
  const worldWitness = /Seed 42/.test(hud) && result.consoleAbsent;
  assert.equal(result.status, 'Conflict');
  assert.equal(worldWitness, false);
  assert.equal(result.inputEligible, false);
});

test('malformed markers, missing caret and omitted prompts are not absence', () => {
  for (const text of ['WYU world console', 'WYU world console | > audio mu',
    'WYU world console | History search: audio mu', `${line('')}\nWYU world console`]) {
    const result = observe(text);
    assert.equal(result.status, 'Malformed');
    assert.equal(result.consoleAbsent, false);
    assert.equal(result.inputEligible, false);
  }
  assert.equal(observe(line('')).prompt, '');
});

test('same-line conflicting occurrences cannot be swallowed by a greedy prompt match', () => {
  const result = observe(`${line('audio mu')} ${line('audio mut')}`);
  assert.equal(result.status, 'Conflict');
});

test('source, prompt and occurrence budgets fail closed with bounded evidence', () => {
  for (const text of ['x'.repeat(8193), line('x'.repeat(257)), Array(17).fill(line('')).join('\n')]) {
    const result = observe(text);
    assert.equal(result.status, 'Malformed');
    assert.equal(result.inputEligible, false);
    for (const source of result.sources) {
      assert.ok(source.extract.length <= 768);
      assert.ok(source.prompts.length <= 16);
      assert.ok(source.prompts.every(prompt => prompt.length <= 256));
    }
  }
  const source = parseConsoleSource('tree', 'x'.repeat(8193));
  assert.equal(source.length, 8193);
  assert.equal(source.truncated, true);
  assert.equal(source.extractTruncated, true);
});

test('a malformed or conflicting title is retained separately and cannot be ignored', () => {
  const result = observe(hud, hud, 'WYU world console');
  assert.equal(result.status, 'Malformed');
  assert.equal(result.sources[0].label, 'window.title');
  assert.equal(result.sources[1].label, 'accessibility.tree');
  assert.equal(result.sources[2].label, 'accessibility.document_text');
});

// ConsoleTests.TheTextKeepsTheFormOfThePresentPanel checks that the new console writes these lines.
test('the text of the drawn console reads like the one of the panel', () => {
  const published = text => `WYU world console | ${text.replaceAll('\n', ' | ')}`;
  const open = published('> status\nSeed 12\n> audio mu▏');
  assert.equal(consolePromptEquals(observe(open), 'audio mu'), true);
  // While the player searches, no prompt is ready for input.
  assert.equal(observe(published('History search: mu▏ | Match: audio mute')).inputEligible, false);
});
