"""Teste do wrapper: python3 teste.py <pasta-de-um-repo-com-dev-hml-main>. Sai 0 se tudo bate."""
import os
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from proibido_entrada import ErroPE, LibPE  # noqa: E402

repo = sys.argv[1]
with tempfile.TemporaryDirectory() as tmp:
    ini = os.path.join(tmp, "PE.ini")
    with LibPE() as pe:
        assert pe.nome() == "libpe proibido-ENTRADA", pe.nome()
        print("versão", pe.versao())
        assert pe.config_ler("Esteira", "Ambientes") == ""
        pe.config_gravar_valor("Esteira", "Ambientes", "dev,hml,main")
        pe.config_gravar(ini)
    with LibPE(ini) as pe:
        assert pe.config_ler("Esteira", "Ambientes") == "dev,hml,main"
        r = pe.esteira_conferir("dev", "hml", pasta_repo=repo)
        assert r["aprovado"] and r["veredito"] == "Promocao", r
        r = pe.esteira_conferir("feat/x", "main", pasta_repo=repo)
        assert not r["aprovado"] and r["veredito"] == "PulandoAmbiente" and r["commits"], r
        print("barrado:", r["titulo"], "|", r["commits"][0])
        try:
            pe.esteira_conferir("", "main", pasta_repo=repo)
            raise AssertionError("devia falhar")
        except ErroPE as e:
            assert e.codigo == -2 and "eOrigem" in e.mensagem, e
        try:
            pe.esteira_conferir("dev", "hml", pasta_repo="/nao/existe")
            raise AssertionError("devia falhar")
        except ErroPE as e:
            assert e.codigo == -10 and "não encontrada" in e.mensagem, e
            print("erro tratado:", e.mensagem)
print("python ok")
