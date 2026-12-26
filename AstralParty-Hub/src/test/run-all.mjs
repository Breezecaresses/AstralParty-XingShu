import { readdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const testRoot = new URL('./', import.meta.url);
const projectRoot = fileURLToPath(new URL('../../', import.meta.url));
const suites = readdirSync(testRoot).filter(name => /\.test\.(ts|mjs)$/.test(name)).sort();
const hasNativeStripTypes = Boolean(process.features?.typescript);

function buildNodeArgs(testFile) {
  if (hasNativeStripTypes) {
    return ['--experimental-strip-types', testFile];
  }
  const loaderSource = `
    import { readFile } from 'node:fs/promises';
    import { fileURLToPath } from 'node:url';
    import ts from 'typescript';
    export async function load(url, context, nextLoad) {
      if (url.endsWith('.ts') || url.endsWith('.tsx')) {
        const source = await readFile(fileURLToPath(url), 'utf8');
        const out = ts.transpileModule(source, {
          fileName: fileURLToPath(url),
          compilerOptions: {
            module: ts.ModuleKind.ESNext,
            target: ts.ScriptTarget.ES2022,
            jsx: ts.JsxEmit.ReactJSX,
            verbatimModuleSyntax: false,
          },
        });
        return { format: 'module', shortCircuit: true, source: out.outputText };
      }
      return nextLoad(url, context);
    }
  `;
  const registerSource = `import { register } from 'node:module'; register(${JSON.stringify('data:text/javascript;base64,' + Buffer.from(loaderSource).toString('base64'))}, import.meta.url);`;
  const registerUrl = 'data:text/javascript;base64,' + Buffer.from(registerSource).toString('base64');
  return ['--import', registerUrl, testFile];
}

let failed = 0;
for (const name of suites) {
  const result = spawnSync(process.execPath, buildNodeArgs(fileURLToPath(new URL(name, testRoot))), {
    cwd: projectRoot, encoding: 'utf8', timeout: 60_000,
  });
  const output = (result.stdout || '') + (result.stderr || '');
  // Some historical suites logged exceptions without setting a failing exit code.
  const passed = !result.error && result.status === 0 && !/\[FAIL\]|\[TEST_EXCEPTION\]/.test(output);
  console.log(`${passed ? 'PASS' : 'FAIL'} ${name}`);
  if (!passed) {
    failed++;
    if (result.error) console.error(result.error.message);
    console.error(output);
  }
}
console.log(`${suites.length - failed}/${suites.length} suites passed`);
process.exitCode = failed ? 1 : 0;
