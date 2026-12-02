// node teste.js <pasta-do-repo>
'use strict';
const assert = require('node:assert');
const { LibPE, ErroPE } = require('./proibido-entrada');
const repo = process.argv[2];
const pe = new LibPE();
console.log('versão', pe.versao());
let r = pe.esteiraConferir('dev', 'hml', { pastaRepo: repo });
assert.ok(r.aprovado && r.veredito === 'Promocao', JSON.stringify(r));
r = pe.esteiraConferir('feat/x', 'main', { pastaRepo: repo });
assert.ok(!r.aprovado && r.veredito === 'PulandoAmbiente', JSON.stringify(r));
console.log('barrado:', r.titulo, '|', r.commits[0]);
assert.throws(() => pe.esteiraConferir('dev', 'hml', { pastaRepo: '/nao/existe' }), (e) => e instanceof ErroPE && e.codigo === -10);
pe.finalizar();
console.log('node ok');
