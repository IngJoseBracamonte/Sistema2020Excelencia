import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';

function runVersionGenerator({
  buildSha = '',
  renderGitCommit = '',
  renderGitBranch = ''
} = {}) {
  const fixture = mkdtempSync(join(tmpdir(), 'sat-version-test-'));
  const frontend = join(fixture, 'frontend');
  const scripts = join(frontend, 'scripts');
  const environments = join(frontend, 'src', 'environments');
  const publicDirectory = join(frontend, 'public');

  mkdirSync(scripts, { recursive: true });
  mkdirSync(environments, { recursive: true });
  mkdirSync(publicDirectory, { recursive: true });

  const generatorSource = readFileSync(new URL('./generate-version.mjs', import.meta.url), 'utf8');
  writeFileSync(join(scripts, 'generate-version.mjs'), generatorSource, 'utf8');
  writeFileSync(join(frontend, 'package.json'), JSON.stringify({ version: '9.8.7' }), 'utf8');

  const env = { ...process.env };
  for (const key of ['BUILD_SHA', 'RENDER_GIT_COMMIT', 'RENDER_GIT_BRANCH', 'GITHUB_REF_NAME', 'LAST_PR', 'LAST_PR_TITLE']) {
    delete env[key];
  }
  if (buildSha) env.BUILD_SHA = buildSha;
  if (renderGitCommit) env.RENDER_GIT_COMMIT = renderGitCommit;
  if (renderGitBranch) env.RENDER_GIT_BRANCH = renderGitBranch;

  const result = spawnSync(process.execPath, ['scripts/generate-version.mjs'], {
    cwd: frontend,
    env,
    encoding: 'utf8'
  });

  assert.equal(result.status, 0, result.stderr || result.stdout);

  const manifest = JSON.parse(readFileSync(join(publicDirectory, 'version.json'), 'utf8'));
  const buildInfo = readFileSync(join(environments, 'build-info.ts'), 'utf8');

  rmSync(fixture, { recursive: true, force: true });
  return { manifest, buildInfo };
}

test('usa RENDER_GIT_COMMIT y RENDER_GIT_BRANCH sin depender de GitHub Actions', () => {
  const commit = 'abcdef0123456789abcdef0123456789abcdef01';
  const { manifest, buildInfo } = runVersionGenerator({
    renderGitCommit: commit,
    renderGitBranch: 'main'
  });

  assert.equal(manifest.commitSha, commit);
  assert.equal(manifest.branch, 'main');
  assert.equal(manifest.buildId, '9.8.7-base-abcdef012345');
  assert.ok(Number.isFinite(Date.parse(manifest.builtAt)));
  assert.match(buildInfo, /commitSha: "abcdef0123456789abcdef0123456789abcdef01"/);
  assert.match(buildInfo, /branch: "main"/);
});

test('usa BUILD_SHA cuando compila fuera de Render', () => {
  const { manifest, buildInfo } = runVersionGenerator({
    buildSha: 'abcdef0123456789abcdef0123456789abcdef01'
  });

  assert.equal(manifest.commitSha, 'abcdef0123456789abcdef0123456789abcdef01');
  assert.equal(manifest.buildId, '9.8.7-base-abcdef012345');
  assert.match(buildInfo, /buildId: "9\\.8\\.7-base-abcdef012345"/);
});

test('crea un identificador nuevo si no hay commit ni checkout Git', async () => {
  const first = runVersionGenerator();
  await new Promise((resolve) => setTimeout(resolve, 10));
  const second = runVersionGenerator();

  assert.match(first.manifest.buildId, /^9\\.8\\.7-base-build[a-z0-9]+$/);
  assert.match(second.manifest.buildId, /^9\\.8\\.7-base-build[a-z0-9]+$/);
  assert.notEqual(first.manifest.buildId, second.manifest.buildId);
});
