// Minimal Node.js ambient types for `tsconfig.test.json` so `src/test/*.ts`
// can be type-checked offline without requiring `@types/node` in devDependencies.

declare function setImmediate(
  callback: (...args: any[]) => void,
  ...args: any[]
): unknown;

declare const process: {
  readonly env: Record<string, string | undefined>;
  readonly argv: string[];
  readonly platform: string;
  cwd(): string;
  exit(code?: number): never;
};

declare class Buffer extends Uint8Array {
  static from(input: string, encoding?: string): Buffer;
  static from(input: ArrayBufferView | ArrayBufferLike | Iterable<number>): Buffer;
  static concat(list: readonly Uint8Array[], totalLength?: number): Buffer;
  static alloc(size: number, fill?: string | number | Uint8Array): Buffer;
  static isBuffer(obj: unknown): obj is Buffer;
  toString(encoding?: string, start?: number, end?: number): string;
  writeUInt16LE(value: number, offset?: number): number;
  writeUInt32LE(value: number, offset?: number): number;
  readUInt16LE(offset?: number): number;
  readUInt32LE(offset?: number): number;
}

declare module 'node:assert' {
  function assert(value: unknown, message?: string | Error): asserts value;
  namespace assert {
    function ok(value: unknown, message?: string | Error): asserts value;
    function equal(actual: unknown, expected: unknown, message?: string | Error): void;
    function notEqual(actual: unknown, expected: unknown, message?: string | Error): void;
    function strictEqual<T>(actual: unknown, expected: T, message?: string | Error): asserts actual is T;
    function notStrictEqual(actual: unknown, expected: unknown, message?: string | Error): void;
    function deepEqual(actual: unknown, expected: unknown, message?: string | Error): void;
    function deepStrictEqual<T>(actual: unknown, expected: T, message?: string | Error): asserts actual is T;
    function notDeepEqual(actual: unknown, expected: unknown, message?: string | Error): void;
    function notDeepStrictEqual(actual: unknown, expected: unknown, message?: string | Error): void;
    function match(value: string, regExp: RegExp, message?: string | Error): void;
    function doesNotMatch(value: string, regExp: RegExp, message?: string | Error): void;
    function throws(block: () => unknown, error?: RegExp | Function | Object | Error, message?: string | Error): void;
    function doesNotThrow(block: () => unknown, message?: string | Error): void;
    function rejects(block: (() => Promise<unknown>) | Promise<unknown>, error?: RegExp | Function | Object | Error, message?: string | Error): Promise<void>;
    function doesNotReject(block: (() => Promise<unknown>) | Promise<unknown>, message?: string | Error): Promise<void>;
    function fail(message?: string | Error): never;
    const strict: typeof assert;
  }
  export = assert;
}

declare module 'node:assert/strict' {
  import assert = require('node:assert');
  export = assert;
}

declare module 'node:fs' {
  export function readFileSync(path: string | URL, encoding: 'utf8' | 'utf-8'): string;
  export function readFileSync(path: string | URL, options?: { encoding?: 'utf8' | 'utf-8' }): string;
  export function readFileSync(path: string | URL): Buffer;
  export function writeFileSync(path: string | URL, data: string | Uint8Array, encoding?: string): void;
  export function existsSync(path: string | URL): boolean;
  export function readdirSync(path: string | URL, options?: { withFileTypes?: false }): string[];
  export function readdirSync(path: string | URL, options: { withFileTypes: true }): Array<{ name: string; isDirectory(): boolean; isFile(): boolean }>;
  export function statSync(path: string | URL): { size: number; isFile(): boolean; isDirectory(): boolean; mtimeMs: number };
  export function mkdtempSync(prefix: string): string;
  export function rmSync(path: string | URL, options?: { recursive?: boolean; force?: boolean }): void;
  export function mkdirSync(path: string | URL, options?: { recursive?: boolean }): string | undefined;
}

declare module 'node:path' {
  export function join(...paths: string[]): string;
  export function resolve(...paths: string[]): string;
  export function dirname(p: string): string;
  export function basename(p: string, suffix?: string): string;
  export function extname(p: string): string;
  export function relative(from: string, to: string): string;
  export const sep: string;
}

declare module 'node:url' {
  export function fileURLToPath(url: string | URL): string;
  export function pathToFileURL(path: string): URL;
}

declare module 'node:zlib' {
  export function deflateRawSync(buf: Uint8Array | string): Buffer;
  export function inflateRawSync(buf: Uint8Array): Buffer;
  export function gzipSync(buf: Uint8Array | string): Buffer;
  export function gunzipSync(buf: Uint8Array): Buffer;
}

declare module 'node:module' {
  export function stripTypeScriptTypes(source: string): string;
}

declare module 'node:vm' {
  export function runInNewContext(code: string, contextObject?: object): any;
}

declare module 'node:test' {
  export function test(name: string, fn: () => void | Promise<void>): void;
  export function describe(name: string, fn: () => void | Promise<void>): void;
  export function it(name: string, fn: () => void | Promise<void>): void;
  export const mock: {
    method<T extends object, K extends keyof T>(target: T, key: K): T[K] & {
      mock: { callCount(): number; restore(): void };
    };
    timers: {
      enable(options?: { apis?: string[]; now?: number | Date }): void;
      reset(): void;
      tick(ms: number): void;
    };
  };
}
