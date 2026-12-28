// Pure, fail-closed classification. No UI, clock, filesystem or input access.
const TITLE = 'WYU world console';
const MAX_SOURCE = 8192, MAX_PROMPTS = 16, MAX_PROMPT = 256, MAX_EXTRACT = 768;

export function parseConsoleSource(label, value) {
  const available = typeof value === 'string' && value.trim().length > 0;
  if (!available) return { label, status: 'Unavailable', available: false, length: 0, truncated: false, extract: '', prompts: [] };
  const truncated = value.length > MAX_SOURCE;
  const text = value.slice(0, MAX_SOURCE);
  const prompts = [];
  let malformed = truncated, occurrences = 0;
  for (const match of text.matchAll(/WYU world console/g)) {
    occurrences++;
    if (occurrences > MAX_PROMPTS) { malformed = true; break; }
    const tail = text.slice(match.index + TITLE.length).split(TITLE, 1)[0].split(/[\r\n]/, 1)[0];
    const prompt = tail.match(/^[^\r\n]*\|\s*> ([^▏\r\n]*)▏/);
    if (!prompt || prompt[1].length > MAX_PROMPT) { malformed = true; continue; }
    prompts.push(prompt[1]);
  }
  const conflict = new Set(prompts).size > 1;
  return { label, available, status: conflict ? 'Conflict' : malformed ? 'Malformed' : occurrences ? 'Consistent' : 'Absent',
    length: value.length, truncated, extract: text.slice(0, MAX_EXTRACT), extractTruncated: value.length > MAX_EXTRACT, prompts };
}

export function classifyConsoleObservation({ title, tree, documentText }) {
  const sources = [parseConsoleSource('window.title', title), parseConsoleSource('accessibility.tree', tree),
    parseConsoleSource('accessibility.document_text', documentText)];
  const prompts = sources.flatMap(source => source.prompts);
  let status;
  if (sources.some(source => source.status === 'Conflict') || new Set(prompts).size > 1) status = 'Conflict';
  else if (sources.some(source => source.status === 'Malformed')) status = 'Malformed';
  // Both independent AX channels must be present. A title alone, or a missing
  // channel, never establishes console absence or a complete prompt witness.
  else if (sources.slice(1).some(source => !source.available)) status = 'Unavailable';
  else if (sources.slice(1).some(source => source.status === 'Absent') && prompts.length) status = 'Conflict';
  else status = prompts.length ? 'Consistent' : 'Absent';
  return { status, sources, prompt: status === 'Consistent' ? prompts[0] : null,
    consoleAbsent: status === 'Absent', inputEligible: status === 'Absent' || status === 'Consistent' };
}

export function consolePromptEquals(observation, expected) {
  return observation.status === 'Consistent' && observation.prompt === expected;
}
