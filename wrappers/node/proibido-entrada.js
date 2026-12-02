// Wrapper Node.js da libpe (proibido-ENTRADA), com koffi (npm i koffi). LGPL 2.1 ou posterior.
// Comunidade DevHumilde, sem custo.
//
//   const { LibPE } = require('./proibido-entrada');
//   const pe = new LibPE('PE.ini');
//   const r = pe.esteiraConferir('hotfix/x', 'main', { pastaRepo: '.' });
//   pe.finalizar();
'use strict';
const path = require('node:path');
const koffi = require('koffi');

const PE_OK = 0;
const PE_BARRADO = 1;

class ErroPE extends Error {
  constructor(codigo, mensagem) {
    super(`libpe ${codigo}: ${mensagem}`);
    this.codigo = codigo;
    this.mensagem = mensagem;
  }
}

function nomeLib() {
  if (process.platform === 'win32') return 'libpe.dll';
  return process.platform === 'darwin' ? 'libpe.dylib' : 'libpe.so';
}

class LibPE {
  constructor(arqConfig = '', caminhoLib = process.env.PE_LIB || path.join(__dirname, nomeLib())) {
    const lib = koffi.load(caminhoLib);
    // esTamanho entra com o tamanho do buffer e volta com o da resposta: precisa ser inout.
    const buf = 'char *', tam = koffi.inout(koffi.pointer('int'));
    this.f = {
      Inicializar: lib.func('int PE_Inicializar(const char *)'),
      Finalizar: lib.func('int PE_Finalizar()'),
      Nome: lib.func('PE_Nome', 'int', [buf, tam]),
      Versao: lib.func('PE_Versao', 'int', [buf, tam]),
      UltimoRetorno: lib.func('PE_UltimoRetorno', 'int', [buf, tam]),
      ConfigLerValor: lib.func('PE_ConfigLerValor', 'int', ['const char *', 'const char *', buf, tam]),
      ConfigGravarValor: lib.func('int PE_ConfigGravarValor(const char *, const char *, const char *)'),
      ConfigGravar: lib.func('int PE_ConfigGravar(const char *)'),
      EsteiraConferir: lib.func('PE_EsteiraConferir', 'int', ['const char *', 'const char *', 'const char *', 'const char *', buf, tam]),
    };
    this.checar(this.f.Inicializar(arqConfig || ''));
  }

  finalizar() { this.f.Finalizar(); }
  nome() { return this.texto((b, t) => this.f.Nome(b, t)).resposta; }
  versao() { return this.texto((b, t) => this.f.Versao(b, t)).resposta; }
  configLer(sessao, chave) { return this.texto((b, t) => this.f.ConfigLerValor(sessao, chave, b, t)).resposta; }
  configGravarValor(sessao, chave, valor) { this.checar(this.f.ConfigGravarValor(sessao, chave, valor)); }
  configGravar(arqConfig = '') { this.checar(this.f.ConfigGravar(arqConfig)); }

  /** Barrado não é exceção: veja r.aprovado. */
  esteiraConferir(origem, destino, { sha = '', pastaRepo = '' } = {}) {
    return JSON.parse(this.texto((b, t) => this.f.EsteiraConferir(origem, destino, sha, pastaRepo, b, t)).resposta);
  }

  texto(chamar, tamanho = 1024) {
    let b = Buffer.alloc(tamanho);
    let t = [tamanho];
    const codigo = this.checar(chamar(b, t));
    if (t[0] >= tamanho) { // cortou: a resposta inteira está no último retorno
      b = Buffer.alloc(t[0] + 1);
      t = [t[0] + 1];
      this.f.UltimoRetorno(b, t);
    }
    return { codigo, resposta: b.subarray(0, Math.min(t[0], b.length - 1)).toString('utf8') };
  }

  checar(codigo) {
    if (codigo < 0) {
      const b = Buffer.alloc(4096);
      const t = [4096];
      this.f.UltimoRetorno(b, t);
      throw new ErroPE(codigo, b.subarray(0, Math.min(t[0], 4095)).toString('utf8'));
    }
    return codigo;
  }
}

module.exports = { LibPE, ErroPE, PE_OK, PE_BARRADO };
