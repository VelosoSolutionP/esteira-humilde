"""Wrapper Python da libpe (proibido-ENTRADA). LGPL 2.1 ou posterior. Comunidade DevHumilde, sem custo.

    from proibido_entrada import LibPE

    with LibPE("PE.ini") as pe:                      # procura libpe.so/.dll/.dylib ao lado deste arquivo ou em PE_LIB
        r = pe.esteira_conferir("hotfix/x", "main", pasta_repo=".")
        print(r["aprovado"], r["titulo"], r["mensagem"])

Só biblioteca padrão (ctypes, json). Respostas maiores que o buffer são lidas pelo PE_UltimoRetorno, como no ACBrLib.
"""
import ctypes
import json
import os
import sys

PE_OK, PE_BARRADO = 0, 1


class ErroPE(Exception):
    def __init__(self, codigo, mensagem):
        super().__init__(f"libpe {codigo}: {mensagem}")
        self.codigo = codigo
        self.mensagem = mensagem


def _nome_lib():
    if sys.platform.startswith("win"):
        return "libpe.dll"
    return "libpe.dylib" if sys.platform == "darwin" else "libpe.so"


class LibPE:
    def __init__(self, arq_config="", caminho_lib=None):
        caminho = caminho_lib or os.environ.get("PE_LIB") or os.path.join(os.path.dirname(os.path.abspath(__file__)), _nome_lib())
        self._lib = ctypes.CDLL(caminho)
        c, i = ctypes.c_char_p, ctypes.POINTER(ctypes.c_int)
        assinaturas = {
            "PE_Inicializar": [c], "PE_Finalizar": [],
            "PE_Nome": [c, i], "PE_Versao": [c, i], "PE_UltimoRetorno": [c, i],
            "PE_ConfigLerValor": [c, c, c, i], "PE_ConfigGravarValor": [c, c, c], "PE_ConfigGravar": [c],
            "PE_EsteiraConferir": [c, c, c, c, c, i],
        }
        for nome, args in assinaturas.items():
            f = getattr(self._lib, nome)
            f.argtypes, f.restype = args, ctypes.c_int
        self._checar(self._lib.PE_Inicializar(_b(arq_config)))

    # ---- ciclo de vida ----
    def finalizar(self):
        if self._lib is not None:
            self._lib.PE_Finalizar()
            self._lib = None

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.finalizar()

    # ---- informações ----
    def nome(self):
        return self._texto(self._lib.PE_Nome)

    def versao(self):
        return self._texto(self._lib.PE_Versao)

    def ultimo_retorno(self):
        return self._texto(self._lib.PE_UltimoRetorno)

    # ---- configuração ----
    def config_ler(self, sessao, chave):
        return self._texto(lambda b, t: self._lib.PE_ConfigLerValor(_b(sessao), _b(chave), b, t))

    def config_gravar_valor(self, sessao, chave, valor):
        self._checar(self._lib.PE_ConfigGravarValor(_b(sessao), _b(chave), _b(valor)))

    def config_gravar(self, arq_config=""):
        self._checar(self._lib.PE_ConfigGravar(_b(arq_config)))

    # ---- componente Esteira ----
    def esteira_conferir(self, origem, destino, sha="", pasta_repo=""):
        """Devolve o dicionário da resposta. Barrado não é exceção: veja r["aprovado"]."""
        return json.loads(self._texto(lambda b, t: self._lib.PE_EsteiraConferir(_b(origem), _b(destino), _b(sha), _b(pasta_repo), b, t)))

    # ---- apoio ----
    def _texto(self, funcao, tamanho=1024):
        buf = ctypes.create_string_buffer(tamanho)
        t = ctypes.c_int(tamanho)
        codigo = funcao(buf, ctypes.byref(t))
        self._checar(codigo)
        if t.value >= tamanho:  # cortou: a resposta inteira está no último retorno
            buf = ctypes.create_string_buffer(t.value + 1)
            t = ctypes.c_int(t.value + 1)
            self._lib.PE_UltimoRetorno(buf, ctypes.byref(t))
        return buf.value.decode("utf-8")

    def _checar(self, codigo):
        if codigo < 0:
            buf = ctypes.create_string_buffer(4096)
            t = ctypes.c_int(4096)
            self._lib.PE_UltimoRetorno(buf, ctypes.byref(t))
            raise ErroPE(codigo, buf.value.decode("utf-8"))
        return codigo


def _b(s):
    return (s or "").encode("utf-8")
