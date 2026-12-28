import { execFileSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = dirname(__filename);
const frontendRoot = resolve(__dirname, '..');
const packageJsonPath = resolve(frontendRoot, 'package.json');
const buildInfoPath = resolve(frontendRoot, 'src/environments/build-info.ts');

const TRUSTED_GIT_PATHS =
  process.platform === 'win32'
    ? [
        'C:\\Program Files\\Git\\cmd\\git.exe',
        'C:\\Program Files\\Git\\bin\\git.exe',
        'C:\\Program Files (x86)\\Git\\cmd\\git.exe'
      ]
    : ['/usr/bin/git', '/usr/local/bin/git', '/opt/homebrew/bin/git'];

function resolveGitExecutable() {
  return TRUSTED_GIT_PATHS.find((candidate) => existsSync(candidate)) || null;
}

function runGit(args) {
  const gitBinary = resolveGitExecutable();
  if (!gitBinary) {
    return null;
  }
  return execFileSync(gitBinary, args, {
    cwd: frontendRoot,
    encoding: 'utf8',
    stdio: ['ignore', 'pipe', 'ignore']
  });
}

function readPackageVersion() {
  const pkg = JSON.parse(readFileSync(packageJsonPath, 'utf8'));
  return String(pkg.version || '4.0.0').trim();
}

function normalizePr(pr) {
  const cleaned = String(pr || '').trim();
  if (!cleaned) {
    return '';
  }
  const match = /#?(\d+)/.exec(cleaned);
  return match ? '#' + match[1] : cleaned;
}

function sanitizeSingleLine(value) {
  return String(value || '')
    .replace(/[\r\n]+/g, ' ')
    .replace(/\s+/g, ' ')
    .trim()
    .slice(0, 160);
}

function readExistingBuildInfo() {
  if (!existsSync(buildInfoPath)) {
    return { lastPr: '', lastPrTitle: '' };
  }
  const content = readFileSync(buildInfoPath, 'utf8');
  const prMatch = /lastPr:\s*(['"])(.*?)\1/.exec(content);
  const titleMatch = /lastPrTitle:\s*(['"])(.*?)\1/.exec(content);
  return {
    lastPr: prMatch ? prMatch[2] : '',
    lastPrTitle: titleMatch ? titleMatch[2] : ''
  };
}

function detectLatestPrFromGit() {
  try {
    // El primer padre representa la línea de integración de la rama desplegada.
    const raw = runGit(['log', '--first-parent', '-n', '50', '--format=%s%x1f%b%x1e']);
    if (!raw) {
      return null;
    }

    const commits = raw.split('\x1e');
    for (const entry of commits) {
      const trimmed = entry.trim();
      if (!trimmed) continue;

      const [subject = '', body = ''] = trimmed.split('\x1f');
      const trimmedSubject = subject.trim();

      // Caso 1: Merge commit estándar de GitHub ("Merge pull request #115 from ...")
      const mergeMatch = /^Merge pull request #(\d+)\b/i.exec(trimmedSubject);
      if (mergeMatch) {
        const firstBodyLine = body
          .split(/\r?\n/)
          .map((line) => line.trim())
          .find((line) => line.length > 0);
        return {
          lastPr: '#' + mergeMatch[1],
          lastPrTitle: sanitizeSingleLine(firstBodyLine || '')
        };
      }

      // Caso 2: Squash merge de GitHub ("feat(...): descripción (#115)")
      const squashMatch = /\(#(\d+)\)$/.exec(trimmedSubject);
      if (squashMatch) {
        const titlePart = trimmedSubject.slice(0, squashMatch.index).trim();
        return {
          lastPr: '#' + squashMatch[1],
          lastPrTitle: sanitizeSingleLine(titlePart)
        };
      }
    }
  } catch {
    // Sin contexto git (ej. build aislado de Docker sin .git).
  }

  return null;
}

const version = readPackageVersion();
const envPr = normalizePr(process.env.LAST_PR);
const envPrTitle = sanitizeSingleLine(process.env.LAST_PR_TITLE);

let lastPr = envPr;
let lastPrTitle = envPrTitle;

if (!lastPr) {
  const gitInfo = detectLatestPrFromGit();
  if (gitInfo?.lastPr) {
    lastPr = gitInfo.lastPr;
    if (!lastPrTitle && gitInfo.lastPrTitle) {
      lastPrTitle = gitInfo.lastPrTitle;
    }
  }
}

if (!lastPr) {
  const existing = readExistingBuildInfo();
  lastPr = normalizePr(existing.lastPr);
  if (!lastPrTitle) {
    lastPrTitle = sanitizeSingleLine(existing.lastPrTitle);
  }
}

const publicVersionJsonPath = resolve(frontendRoot, 'public/version.json');

function normalizeCommitSha(value) {
  const match = String(value || '').trim().match(/[0-9a-f]{7,64}/i);
  return match ? match[0].toLowerCase() : '';
}

function detectCommitSha() {
  // Render expone estos datos en el entorno de compilación: no requiere GitHub Actions.
  const renderCommit = normalizeCommitSha(process.env.RENDER_GIT_COMMIT);
  if (renderCommit) {
    return renderCommit;
  }

  const buildSha = normalizeCommitSha(process.env.BUILD_SHA);
  if (buildSha) {
    return buildSha;
  }

  try {
    return normalizeCommitSha(runGit(['rev-parse', 'HEAD']));
  } catch {
    return '';
  }
}

function detectGitBranch() {
  const renderBranch = String(process.env.RENDER_GIT_BRANCH || '').trim();
  if (renderBranch) {
    return sanitizeSingleLine(renderBranch);
  }

  const githubBranch = String(process.env.GITHUB_REF_NAME || '').trim();
  if (githubBranch) {
    return sanitizeSingleLine(githubBranch);
  }

  try {
    const branch = String(runGit(['rev-parse', '--abbrev-ref', 'HEAD']) || '').trim();
    return branch && branch !== 'HEAD' ? sanitizeSingleLine(branch) : '';
  } catch {
    return '';
  }
}

const commitSha = detectCommitSha();
const branch = detectGitBranch();
const builtAt = new Date().toISOString();
const shortSha = commitSha.slice(0, 12);
// Render y otros builds Docker pueden compilar sin .git ni variables de CI.
// En ese caso se genera un token distinto por compilación.
const buildIdentifier = shortSha || 'build' + Date.now().toString(36) + randomUUID().replaceAll('-', '');
const prToken = lastPr ? lastPr.replace('#', 'pr') : 'base';
const buildId = [version, prToken, buildIdentifier].join('-');
const fullVersion = lastPr ? version + ' (PR ' + lastPr + ')' : version;

const output = [
  '// Archivo sincronizado automáticamente por scripts/generate-version.mjs',
  'export interface SystemBuildInfo {',
  '  version: string;',
  '  lastPr: string;',
  '  lastPrTitle: string;',
  '  fullVersion: string;',
  '  buildId: string;',
  '  commitSha: string;',
  '  branch: string;',
  '  builtAt: string;',
  '}',
  '',
  'export const BUILD_INFO: SystemBuildInfo = {',
  '  version: ' + JSON.stringify(version) + ',',
  '  lastPr: ' + JSON.stringify(lastPr) + ',',
  '  lastPrTitle: ' + JSON.stringify(lastPrTitle) + ',',
  '  fullVersion: ' + JSON.stringify(fullVersion) + ',',
  '  buildId: ' + JSON.stringify(buildId) + ',',
  '  commitSha: ' + JSON.stringify(commitSha) + ',',
  '  branch: ' + JSON.stringify(branch) + ',',
  '  builtAt: ' + JSON.stringify(builtAt),
  '};',
  ''
].join('\n');

const currentContent = existsSync(buildInfoPath) ? readFileSync(buildInfoPath, 'utf8') : '';
if (currentContent !== output) {
  writeFileSync(buildInfoPath, output, 'utf8');
  console.log('[version] build-info.ts actualizado -> v' + fullVersion + ' [' + buildId + ']');
} else {
  console.log('[version] build-info.ts ya está sincronizado -> v' + fullVersion + ' [' + buildId + ']');
}

const versionManifest = JSON.stringify(
  {
    version,
    lastPr,
    lastPrTitle,
    fullVersion,
    buildId,
    commitSha,
    branch,
    builtAt
  },
  null,
  2
) + '\n';

const currentManifest = existsSync(publicVersionJsonPath) ? readFileSync(publicVersionJsonPath, 'utf8') : '';
if (currentManifest !== versionManifest) {
  writeFileSync(publicVersionJsonPath, versionManifest, 'utf8');
  console.log('[version] public/version.json actualizado -> ' + buildId);
}
