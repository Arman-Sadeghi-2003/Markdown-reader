const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const web = path.resolve(__dirname, '../../MarkdownReader/Web');
const context = vm.createContext({window: {}, document: {}, mermaid: {initialize() {}},
  getComputedStyle: () => ({ getPropertyValue: () => '' })});
for (const file of ['libs/marked.min.js', 'js/config.js'])
  vm.runInContext(fs.readFileSync(path.join(web, file), 'utf8'), context);
const fixture = path.join(__dirname, 'corpus.md');
const original = fs.readFileSync(fixture, 'utf8').replace(/^\uFEFF/, '');
const variant = execFileSync('dotnet', ['run', '--no-build', '--project', __dirname, '--', fixture], {encoding:'utf8'});
const html = context.marked.parse(original);
const translated = decodeURI(context.marked.parse(variant));
let expected = html;
for (const [before, after] of [['Guide','راهنما'], ['guide','راهنما'], ['Read this','می‌خوانم'],
  ['Status','الحالة'], ['日本語','中文'], ['Figure','شکل'], ['Repeat','تکرار']])
  expected = expected.replaceAll(before, after);
assert.equal(translated, expected);
for (const token of ['<table>', 'type="checkbox"', 'href="#راهنما-1"', 'id="راهنما-1"',
  'assets/local.png', 'https://example.org/reference', 'id_42', 'language-json'])
  assert.ok(translated.includes(token), token);
console.log('Markdig source edits match bundled Marked rendering.');

