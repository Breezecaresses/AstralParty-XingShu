import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';

// Every launcher stylesheet ends up on the same page, so a class styled on its own in two files
// means two unrelated parts restyle each other. The feedback cat once shared `.xs-cat` with the
// tiles on the Data and Tools pages and pinned them to a corner of the window.
const root = new URL('../xs/', import.meta.url);

/** Styled in two places on purpose: the second file only adjusts the shared part. */
const SHARED = ['.xs-input', '.xs-portal', '.xs-root', '.xs-row-main', '.xs-set-side'];

function ownClasses(css: string): Set<string> {
  const found = new Set<string>();
  for (const [, selectors] of css.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/(?:^|[{};])\s*([^{};@]+)\{/g)) {
    for (const selector of selectors.split(',')) {
      if (/^\.[\w-]+$/.test(selector.trim())) found.add(selector.trim());
    }
  }
  return found;
}

function stylesheets(folder = ''): string[] {
  return readdirSync(new URL(folder, root), { withFileTypes: true }).flatMap((entry) => {
    const name = folder + entry.name;
    if (entry.isDirectory()) return stylesheets(`${name}/`);
    return name.endsWith('.css') ? [name] : [];
  });
}

const owners = new Map<string, string[]>();
const files = stylesheets().filter((name) => !name.startsWith('web/')).sort();
assert.ok(files.includes('launcher/catalog.css') && files.includes('launcher/feedback/feedbackSpot.css'), 'launcher stylesheets were not found');
for (const file of files) {
  for (const name of ownClasses(readFileSync(new URL(file, root), 'utf8'))) {
    owners.set(name, [...(owners.get(name) ?? []), file]);
  }
}

const clashes = [...owners].filter(([name, where]) => where.length > 1 && !SHARED.includes(name));
assert.deepEqual(clashes, [], 'the same class is styled on its own in more than one launcher stylesheet');

console.log('launcher style names: ok');
