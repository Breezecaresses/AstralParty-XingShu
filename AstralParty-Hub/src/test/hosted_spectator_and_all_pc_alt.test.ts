import { strict as assert } from 'node:assert';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { RuntimeSessionResolver } from '../services/runtimeSessionResolver.ts';
import { GameAccountService, MemoryStorage } from '../services/gameAccountService.ts';
import {
  DEFAULT_HOSTED_OBSERVER_AGREEMENT,
  CloudManagedSpectatorAccountProvider,
} from '../services/cloudManagedAccountProvider.ts';
import type { RuntimeSession } from '../types/runtimeSession.ts';

const ALL_PC_PLATFORMS = ['STEAM_CN', 'STEAM_GLOBAL', 'TAPTAP', 'BILIBILI', 'WEGAME'] as const;

let passed = 0;
let failed = 0;

async function run(name: string, fn: () => void | Promise<void>) {
  try {
    await fn();
    passed++;
    console.log(`  [PASS] ${name}`);
  } catch (err) {
    failed++;
    console.error(`  [FAIL] ${name}:`, err);
  }
}

async function main() {
  console.log('=== All-PC Alt & Cloud Hosted Spectator Verification ===');

  await run('Every PC platform (STEAM_CN, STEAM_GLOBAL, TAPTAP, BILIBILI, WEGAME) works as USER_SPECTATOR', () => {
    for (const altPlatform of ALL_PC_PLATFORMS) {
      const mainPlatform = altPlatform === 'STEAM_CN' ? 'BILIBILI' : 'STEAM_CN';
      const storage = new MemoryStorage();
      const accountSvc = new GameAccountService(storage);
      accountSvc.bindAccount(200001, 'MAIN', mainPlatform, '主号');
      accountSvc.bindAccount(200002, 'USER_SPECTATOR', altPlatform, '小号');

      const resolver = new RuntimeSessionResolver();
      resolver.setBindings(accountSvc.getBindings());

      const sessions: RuntimeSession[] = [
        {
          connectionId: `conn-main-${mainPlatform}`,
          platformId: mainPlatform,
          processId: 1001,
          playerId: 200001,
          status: 'CONNECTED',
          connectedAt: new Date().toISOString(),
          lastSeenAt: new Date().toISOString(),
        },
        {
          connectionId: `conn-alt-${altPlatform}`,
          platformId: altPlatform,
          processId: 2002,
          playerId: 200002,
          status: 'CONNECTED',
          connectedAt: new Date().toISOString(),
          lastSeenAt: new Date().toISOString(),
        },
      ];

      const resolved = resolver.resolve(sessions, 'USER_OWNED');
      assert.equal(resolved.mainSession?.platformId, mainPlatform, `MAIN platform for alt=${altPlatform}`);
      assert.equal(resolved.spectatorSession?.platformId, altPlatform, `USER_SPECTATOR platform=${altPlatform}`);
      assert.equal(resolved.selectedSpectatorConnectionId, `conn-alt-${altPlatform}`);
      assert.equal(resolved.isSpectatorReady, true);
    }
  });

  await run('Pending USER_SPECTATOR on non-TapTap PC platform (e.g. WEGAME / BILIBILI / STEAM_CN) resolves without TapTap lock', () => {
    for (const altPlatform of ['WEGAME', 'BILIBILI', 'STEAM_CN', 'STEAM_GLOBAL'] as const) {
      const resolver = new RuntimeSessionResolver();
      resolver.setBindings([]);
      const sessions: RuntimeSession[] = [
        {
          connectionId: `pending-${altPlatform}`,
          platformId: altPlatform,
          processId: 3003,
          playerId: null,
          expectedBoundPlayerId: 500002,
          boundRole: 'USER_SPECTATOR',
          status: 'CONNECTED',
          connectedAt: new Date().toISOString(),
          lastSeenAt: new Date().toISOString(),
        },
      ];
      const resolved = resolver.resolve(sessions, 'USER_OWNED');
      assert.equal(resolved.spectatorSession?.role, 'PENDING_SPECTATOR', `Pending alt on ${altPlatform}`);
      assert.equal(resolved.spectatorSession?.platformId, altPlatform);
    }
  });

  await run('Hosting agreement contains all required treaty clauses (public dispatch, owner priority, anti-kick-out, withdraw)', () => {
    assert.ok(DEFAULT_HOSTED_OBSERVER_AGREEMENT.version.length >= 6);
    const fullText = DEFAULT_HOSTED_OBSERVER_AGREEMENT.clauses.join('\n');
    assert.ok(fullText.includes('公共观战调度'), 'Includes public dispatch clause');
    assert.ok(fullText.includes('绝对优先'), 'Includes owner priority clause');
    assert.ok(fullText.includes('绝不顶号'), 'Includes anti-kick-out clause');
    assert.ok(fullText.includes('撤回'), 'Includes withdrawal clause');
  });

  await run('CloudManagedSpectatorAccountProvider safely falls back outside desktop runtime', async () => {
    const provider = new CloudManagedSpectatorAccountProvider();
    assert.equal(provider.executionMode, 'CLOUD_POOL');
    const st = await provider.getStatus();
    assert.equal(st.executionMode, 'CLOUD_POOL');
    assert.equal(st.status, 'SERVICE_NOT_CONFIGURED');
  });

  await run('Spectator UI wires HostedObserverPanel and all-PC alt guidance', () => {
    const dir = path.dirname(fileURLToPath(import.meta.url));
    const pageSrc = fs.readFileSync(path.resolve(dir, '../xs/launcher/tools/spectator/SpectatorPage.tsx'), 'utf-8');
    const panelSrc = fs.readFileSync(path.resolve(dir, '../xs/launcher/tools/spectator/HostedObserverPanel.tsx'), 'utf-8');
    // Signing in to the alt is shared with the hands guide.
    const authSrc = fs.readFileSync(path.resolve(dir, '../xs/launcher/hands/useHostedAuth.ts'), 'utf-8');
    assert.ok(pageSrc.includes('HostedObserverPanel'), 'SpectatorPage renders HostedObserverPanel');
    assert.ok(panelSrc.includes('useHostedAuth({'), 'HostedObserverPanel signs in through the shared hook');
    assert.ok(authSrc.includes('agreementAccepted: true'), 'Enrollment requires agreementAccepted');
    assert.ok(authSrc.includes('startHostedObserverQrAuth'), 'Enrollment supports all-platform QR/browser login');
    assert.ok(authSrc.includes('startHostedObserverNativeAuth'), 'Enrollment supports local PC channel enrollment');
    assert.ok(panelSrc.includes('yieldHostedObserver'), 'HostedObserverPanel supports proactive anti-kick-out yield');
  });

  console.log(`\nALL-PC ALT & HOSTED SPECTATOR RESULTS: ${passed} PASSED, ${failed} FAILED`);
  if (failed > 0) process.exit(1);
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
