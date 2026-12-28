// Reads the generated client types (src/shared/api/schema.d.ts) and writes a compact JSON description of every API
// operation: method, address, path and query parameters with their types and formats, the body with its media type and
// fields. Runs on Windows. usage: node extract-spec.mjs OUT.json
import { createRequire } from 'node:module';
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../../../../..');
const ts = createRequire(join(root, 'src/ODC.Client/package.json'))('typescript');
const file = join(root, 'src/ODC.Client/src/shared/api/schema.d.ts');
const source = ts.createSourceFile(file, readFileSync(file, 'utf8'), ts.ScriptTarget.Latest, true);
const named = Object.fromEntries(source.statements.filter(s => s.name).map(s => [s.name.text, s]));
const nameOf = m => m.name.text ?? m.name.getText();
const member = (node, name) => node.members?.find(m => m.name && nameOf(m) === name)?.type;
const schemas = member(named.components, 'schemas');
const formatOf = m => /Format:\s*([\w-]+)/.exec(source.text.slice(m.getFullStart(), m.getStart()))?.[1];

function describe(type, depth = 0) {
    if (!type) return 'unknown';
    if (ts.isUnionTypeNode(type)) {
        const parts = type.types.filter(t => t.getText() !== 'null' && t.getText() !== 'undefined');
        if (parts.every(p => ts.isLiteralTypeNode(p))) return { enum: parts.map(p => p.literal.text) };
        return describe(parts[0], depth);
    }
    if (ts.isLiteralTypeNode(type)) return { enum: [type.literal.text] };
    if (ts.isParenthesizedTypeNode(type)) return describe(type.type, depth);
    if (ts.isArrayTypeNode(type)) return { array: describe(type.elementType, depth) };
    if (ts.isIntersectionTypeNode(type)) return { object: Object.assign({}, ...type.types.map(t => describe(t, depth).object ?? {})) };
    if (ts.isIndexedAccessTypeNode(type)) {
        const name = type.indexType.literal.text;
        if (depth > 5) return { ref: name };
        const target = member(schemas, name);
        return target ? describe(target, depth + 1) : { ref: name };
    }
    if (ts.isTypeLiteralNode(type)) {
        const object = {};
        for (const m of type.members) if (m.name) {
            const value = describe(m.type, depth + 1);
            object[nameOf(m)] = typeof value === 'string' ? value + (formatOf(m) ? ':' + formatOf(m) : '') + (m.questionToken ? '?' : '') : value;
        }
        return { object };
    }
    return type.getText();
}

const operations = [];
for (const path of named.paths.members) {
    for (const method of ['get', 'post', 'put', 'patch', 'delete']) {
        const operation = member(path.type, method);
        if (!operation || !operation.members) continue;
        const parameters = member(operation, 'parameters');
        const read = kind => describe(member(parameters, kind)).object ?? {};
        const content = member(member(operation, 'requestBody') ?? {}, 'content');
        operations.push({
            method: method.toUpperCase(),
            path: nameOf(path),
            inPath: read('path'),
            query: read('query'),
            body: content ? { type: nameOf(content.members[0]), schema: describe(content.members[0].type) } : null,
        });
    }
}
writeFileSync(process.argv[2], JSON.stringify(operations));
console.log(operations.length, 'operations');
