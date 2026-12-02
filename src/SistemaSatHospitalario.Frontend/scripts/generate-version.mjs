import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = dirname(__filename);
const frontendRoot = resolve(__dirname, '..');
const packageJsonPath = resolve(frontendRoot, 'package.json');
const buildInfoPath = resolve(frontendRoot, 'src/environments/build-info.ts');

function readPackageVersion() {
  const pkg = JSON.parse(readFileSync(packageJsonPath, 'utf8'));
  return String(pkg.version || '4.0.0').trim();
}

function normalizePr(pr) {
  const cleaned = String(pr || '').trim();
  if (!cleaned) {
    return '';
  }
  const match = cleaned.match(/#?(\d+)/);
  return match ? `#${match[1]}` : cleaned;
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
  const prMatch = content.match(/lastPr:\s*(['"])(.*?)\1/);
  const titleMatch = content.match(/lastPrTitle:\s*(['"])(.*?)\1/);
  return {
    lastPr: prMatch ? prMatch[2] : '',
    lastPrTitle: titleMatch ? titleMatch[2] : ''
  };
}

function detectLatestPrFromGit() {
  try {
    const raw = execFileSync(
      'git',
      ['log', '-n', '50', '--format=%s%x1f%b%x1e'],
      { cwd: frontendRoot, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }
    );

    const commits = raw.split('\x1e');
    for (const entry of commits) {
      const trimmed = entry.trim();
      if (!trimmed) continue;

      const [subject = '', body = ''] = trimmed.split('\x1f');

      // Caso 1: Merge commit estándar de GitHub ("Merge pull request #115 from ...")
      const mergeMatch = subject.match(/^Merge pull request #(\d+)\b/i);
      if (mergeMatch) {
        const firstBodyLine = body
          .split(/\r?\n/)
          .map((line) => line.trim())
          .find((line) => line.length > 0);
        return {
          lastPr: `#${mergeMatch[1]}`,
          lastPrTitle: sanitizeSingleLine(firstBodyLine || '')
        };
      }

      // Caso 2: Squash merge de GitHub ("feat(...): descripción (#115)")
      const squashMatch = subject.match(/^(.*?)\s*\(#(\d+)\)\s*$/);
      if (squashMatch) {
        return {
          lastPr: `#${squashMatch[2]}`,
          lastPrTitle: sanitizeSingleLine(squashMatch[1])
        };
      }
    }
  } catch {
    // Sin contexto git (ej. build aislado de Docker sin .git)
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

function detectGitShortSha() {
  const envSha = String(process.env.BUILD_SHA || '').trim();
  if (envSha) {
    return envSha.slice(0, 12);
  }
  try {
    return execFileSync('git', ['rev-parse', '--short=12', 'HEAD'], {
      cwd: frontendRoot,
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'ignore']
    }).trim();
  } catch {
    return '';
  }
}

const fullVersion = lastPr ? `${version} (PR ${lastPr})` : version;
const shortSha = detectGitShortSha();
const prToken = lastPr ? lastPr.replace('#', 'pr') : 'base';
const buildId = shortSha ? `${version}-${prToken}-${shortSha}` : `${version}-${prToken}`;

const output = `// Archivo sincronizado automáticamente por scripts/generate-version.mjs
export interface SystemBuildInfo {
  version: string;
  lastPr: string;
  lastPrTitle: string;
  fullVersion: string;
  buildId: string;
}

export const BUILD_INFO: SystemBuildInfo = {
  version: ${JSON.stringify(version)},
  lastPr: ${JSON.stringify(lastPr)},
  lastPrTitle: ${JSON.stringify(lastPrTitle)},
  fullVersion: ${JSON.stringify(fullVersion)},
  buildId: ${JSON.stringify(buildId)}
};
`;

const currentContent = existsSync(buildInfoPath) ? readFileSync(buildInfoPath, 'utf8') : '';
if (currentContent !== output) {
  writeFileSync(buildInfoPath, output, 'utf8');
  console.log(`[version] build-info.ts actualizado -> v${fullVersion} [${buildId}]`);
} else {
  console.log(`[version] build-info.ts ya está sincronizado -> v${fullVersion} [${buildId}]`);
}

const versionManifest = `${JSON.stringify(
  {
    version,
    lastPr,
    lastPrTitle,
    fullVersion,
    buildId
  },
  null,
  2
)}\n`;

const currentManifest = existsSync(publicVersionJsonPath) ? readFileSync(publicVersionJsonPath, 'utf8') : '';
if (currentManifest !== versionManifest) {
  writeFileSync(publicVersionJsonPath, versionManifest, 'utf8');
  console.log(`[version] public/version.json actualizado -> ${buildId}`);
}
