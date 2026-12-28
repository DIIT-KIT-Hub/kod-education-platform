import { load, call, show } from './w4lib.mjs'; const s = load(process.argv[2]); show('live negotiate', await call(s, 'POST', '/o/ORG/api/v1/live/negotiate?negotiateVersion=1', { body: '' }));
