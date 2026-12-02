<?php
/**
 * Wrapper PHP da libpe (proibido-ENTRADA), com a extensão FFI (PHP 7.4+, ffi.enable=1 ou preload).
 * LGPL 2.1 ou posterior. Comunidade DevHumilde, sem custo.
 *
 *   $pe = new LibPE('PE.ini');
 *   $r = $pe->esteiraConferir('hotfix/x', 'main', '', '.');   // array: aprovado, veredito, titulo, mensagem...
 *   $pe->finalizar();
 */
declare(strict_types=1);

final class ErroPE extends RuntimeException {}

final class LibPE
{
    public const PE_OK = 0;
    public const PE_BARRADO = 1;

    private const DECLARACOES = <<<'C'
        int PE_Inicializar(const char* eArqConfig);
        int PE_Finalizar(void);
        int PE_Nome(char* sNome, int* esTamanho);
        int PE_Versao(char* sVersao, int* esTamanho);
        int PE_UltimoRetorno(char* sMensagem, int* esTamanho);
        int PE_ConfigLerValor(const char* eSessao, const char* eChave, char* sValor, int* esTamanho);
        int PE_ConfigGravarValor(const char* eSessao, const char* eChave, const char* eValor);
        int PE_ConfigGravar(const char* eArqConfig);
        int PE_EsteiraConferir(const char* eOrigem, const char* eDestino, const char* eSha, const char* ePastaRepo, char* sResposta, int* esTamanho);
        C;

    private FFI $ffi;

    public function __construct(string $arqConfig = '', ?string $caminhoLib = null)
    {
        $nome = PHP_OS_FAMILY === 'Windows' ? 'libpe.dll' : (PHP_OS_FAMILY === 'Darwin' ? 'libpe.dylib' : 'libpe.so');
        $this->ffi = FFI::cdef(self::DECLARACOES, $caminhoLib ?? (getenv('PE_LIB') ?: __DIR__ . '/' . $nome));
        $this->checar($this->ffi->PE_Inicializar($arqConfig));
    }

    public function finalizar(): void { $this->ffi->PE_Finalizar(); }
    public function nome(): string { return $this->texto(fn($b, $t) => $this->ffi->PE_Nome($b, $t))[1]; }
    public function versao(): string { return $this->texto(fn($b, $t) => $this->ffi->PE_Versao($b, $t))[1]; }
    public function configLer(string $sessao, string $chave): string { return $this->texto(fn($b, $t) => $this->ffi->PE_ConfigLerValor($sessao, $chave, $b, $t))[1]; }
    public function configGravarValor(string $sessao, string $chave, string $valor): void { $this->checar($this->ffi->PE_ConfigGravarValor($sessao, $chave, $valor)); }
    public function configGravar(string $arqConfig = ''): void { $this->checar($this->ffi->PE_ConfigGravar($arqConfig)); }

    /** Barrado não é exceção: veja $r['aprovado']. */
    public function esteiraConferir(string $origem, string $destino, string $sha = '', string $pastaRepo = ''): array
    {
        [, $json] = $this->texto(fn($b, $t) => $this->ffi->PE_EsteiraConferir($origem, $destino, $sha, $pastaRepo, $b, $t));
        return json_decode($json, true, 16, JSON_THROW_ON_ERROR);
    }

    /** @return array{int, string} código e resposta inteira */
    private function texto(callable $chamar, int $tamanho = 1024): array
    {
        $b = FFI::new("char[$tamanho]");
        $t = FFI::new('int');
        $t->cdata = $tamanho;
        $codigo = $this->checar($chamar($b, FFI::addr($t)));
        if ($t->cdata >= $tamanho) { // cortou: a resposta inteira está no último retorno
            $n = $t->cdata + 1;
            $b = FFI::new("char[$n]");
            $t->cdata = $n;
            $this->ffi->PE_UltimoRetorno($b, FFI::addr($t));
            $tamanho = $n;
        }
        return [$codigo, FFI::string($b, min($t->cdata, $tamanho - 1))];
    }

    private function checar(int $codigo): int
    {
        if ($codigo < 0) {
            $b = FFI::new('char[4096]');
            $t = FFI::new('int');
            $t->cdata = 4096;
            $this->ffi->PE_UltimoRetorno($b, FFI::addr($t));
            throw new ErroPE("libpe $codigo: " . FFI::string($b, min($t->cdata, 4095)), $codigo);
        }
        return $codigo;
    }
}
