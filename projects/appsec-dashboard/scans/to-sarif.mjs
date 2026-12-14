// Converts SCA output that has no SARIF mode into SARIF 2.1.0, so every scan imports the same way.
//   node to-sarif.mjs dotnet <dotnet-list-package.json> <out.sarif>
//   node to-sarif.mjs npm    <npm-audit.json>           <out.sarif> <package-lock.json>
// Run from the repository root: locations are written relative to the current folder.
// Package findings carry properties.package and properties.version; the importer fingerprints them
// by package@version, so a rescan after an upgrade closes them.
import { readFileSync, writeFileSync } from 'node:fs';
import { relative } from 'node:path';

const [, , kind, input, output, lockFile] = process.argv;
const repoRelative = (p) => relative(process.cwd(), p).replace(/\\/g, '/');
// npm audit reports the vulnerable RANGE; the lockfile has the version actually installed.
const lock = lockFile ? JSON.parse(readFileSync(lockFile, 'utf8')) : null;
const installed = (name) => lock?.packages?.[`node_modules/${name}`]?.version;
if (!['dotnet', 'npm'].includes(kind) || !input || !output) {
  console.error('usage: node to-sarif.mjs dotnet|npm <input.json> <output.sarif>');
  process.exit(2);
}

const text = readFileSync(input, 'utf8').replace(/^﻿/, '');
const data = JSON.parse(text.slice(text.indexOf('{')));
const rules = new Map();
const results = [];

// SARIF level by advisory severity. The importer turns levels into an estimated CVSS
// when no score is given, and says so on the finding.
const level = (severity) =>
  ({ critical: 'error', high: 'error', moderate: 'warning', medium: 'warning', low: 'note' })[String(severity).toLowerCase()] ?? 'warning';

function addRule(id, title, help, url, extraTags, score) {
  if (rules.has(id)) return;
  const properties = { tags: ['security', 'CWE-1104', ...extraTags] };
  if (typeof score === 'number' && score > 0) properties['security-severity'] = score.toFixed(1);
  rules.set(id, {
    id,
    shortDescription: { text: title },
    fullDescription: { text: title },
    help: { text: help },
    helpUri: url,
    properties,
  });
}

if (kind === 'dotnet') {
  for (const project of data.projects ?? []) {
    for (const fw of project.frameworks ?? []) {
      for (const pkg of [...(fw.topLevelPackages ?? []), ...(fw.transitivePackages ?? [])]) {
        for (const v of pkg.vulnerabilities ?? []) {
          const advisory = (v.advisoryurl ?? '').split('/').pop() || `${pkg.id}-${pkg.resolvedVersion}`;
          addRule(
            advisory,
            `Vulnerable NuGet package ${pkg.id} ${pkg.resolvedVersion} (${advisory})`,
            `Upgrade ${pkg.id} past the vulnerable range listed in the advisory, rebuild, and rescan. Check transitive references with 'dotnet list package --include-transitive'.`,
            v.advisoryurl,
            [`advisory:${advisory}`],
          );
          results.push({
            ruleId: advisory,
            level: level(v.severity),
            message: { text: `${pkg.id} ${pkg.resolvedVersion} has a known ${v.severity} severity vulnerability: ${v.advisoryurl}` },
            locations: [{ physicalLocation: { artifactLocation: { uri: repoRelative(project.path) } } }],
            properties: { package: pkg.id, version: pkg.resolvedVersion },
          });
        }
      }
    }
  }
} else {
  for (const [name, vuln] of Object.entries(data.vulnerabilities ?? {})) {
    for (const via of vuln.via ?? []) {
      if (typeof via !== 'object') continue; // a string means "vulnerable because of a dependency"; reported under that dependency
      const id = String(via.url ?? via.source).split('/').pop();
      const cwe = (via.cwe ?? []).map((c) => `advisory ${c.replace('-', ' ')}`);
      // Package first, then the advisory title without its trailing " in <package>".
      const shortTitle = via.title.replace(new RegExp(`\\s+in\\s+${name}$`, 'i'), '');
      addRule(
        id,
        `${name} ${installed(name) ?? via.range ?? ''}: ${shortTitle}`.replace(/\s+/g, ' '),
        `Upgrade ${name} out of the affected range (${via.range}). ${vuln.fixAvailable ? 'A fix is available through npm.' : 'No fix in range: replace or override the dependency.'}`,
        via.url,
        [`advisory:${id}`, ...cwe],
        via.cvss?.score,
      );
      results.push({
        ruleId: id,
        level: level(via.severity),
        message: { text: `${name}: ${via.title} (${via.url})` },
        locations: [{ physicalLocation: { artifactLocation: { uri: lockFile ? repoRelative(lockFile) : 'package-lock.json' } } }],
        properties: { package: name, version: installed(name) ?? vuln.range ?? 'unknown' },
      });
    }
  }
}

const sarif = {
  $schema: 'https://json.schemastore.org/sarif-2.1.0.json',
  version: '2.1.0',
  runs: [
    {
      tool: {
        driver: {
          name: kind === 'dotnet' ? 'dotnet-vulnerable-packages' : 'npm-audit',
          informationUri: kind === 'dotnet' ? 'https://learn.microsoft.com/dotnet/core/tools/dotnet-list-package' : 'https://docs.npmjs.com/cli/commands/npm-audit',
          rules: [...rules.values()],
        },
      },
      results,
    },
  ],
};

writeFileSync(output, JSON.stringify(sarif, null, 2));
console.log(`${kind}: ${results.length} result(s), ${rules.size} rule(s) -> ${output}`);
