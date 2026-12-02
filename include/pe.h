/*
 * libpe: componentes proibido-ENTRADA para qualquer linguagem.  LGPL 2.1 ou posterior.
 * Comunidade DevHumilde, sem custo.
 *
 * Costume ACBrLib:
 *  - texto em UTF-8 terminado em zero;
 *  - respostas no buffer do chamador. esTamanho entra com o tamanho do buffer e sai com o tamanho da resposta
 *    inteira (bytes, sem o zero). Se sair >= ao que entrou, a resposta foi cortada: chame PE_UltimoRetorno com um
 *    buffer de esTamanho + 1;
 *  - retorno: PE_OK (0), PE_BARRADO (1, só nas funções de regra) ou negativo = erro, com a mensagem em
 *    PE_UltimoRetorno.
 *  - convenção cdecl em todas as plataformas (inclusive Windows 32 bits);
 *  - uma instância por processo; chamadas de várias threads são serializadas.
 */
#ifndef PROIBIDO_ENTRADA_PE_H
#define PROIBIDO_ENTRADA_PE_H

#ifdef __cplusplus
extern "C" {
#endif

#if defined(_WIN32)
#  define PE_API __declspec(dllimport)
#  define PE_CC  __cdecl
#else
#  define PE_API
#  define PE_CC
#endif

#define PE_OK                   0
#define PE_BARRADO              1
#define PE_NAO_INICIALIZADA    -1
#define PE_PARAMETRO_INVALIDO  -2
#define PE_ERRO               -10

/* Ciclo de vida. eArqConfig: caminho do PE.ini (vazio ou NULL = só valores padrão). */
PE_API int PE_CC PE_Inicializar(const char* eArqConfig);
PE_API int PE_CC PE_Finalizar(void);

PE_API int PE_CC PE_Nome(char* sNome, int* esTamanho);
PE_API int PE_CC PE_Versao(char* sVersao, int* esTamanho);
PE_API int PE_CC PE_UltimoRetorno(char* sMensagem, int* esTamanho);

/* Configuração (PE.ini): [Esteira] Ambientes=dev,hml,main  Remoto=origin */
PE_API int PE_CC PE_ConfigLerValor(const char* eSessao, const char* eChave, char* sValor, int* esTamanho);
PE_API int PE_CC PE_ConfigGravarValor(const char* eSessao, const char* eChave, const char* eValor);
PE_API int PE_CC PE_ConfigGravar(const char* eArqConfig);

/*
 * Componente Esteira: confere a entrada de eOrigem no ambiente eDestino.
 * eSha vazio = ponta da própria origem. ePastaRepo vazio = pasta atual (precisa ser um clone com as branches remotas).
 * Retorno: PE_OK aprovado, PE_BARRADO barrado, negativo erro.
 * Resposta (JSON): {"aprovado":bool,"veredito":"...","titulo":"...","mensagem":"...","correcao":"...","commits":[...]}
 */
PE_API int PE_CC PE_EsteiraConferir(const char* eOrigem, const char* eDestino, const char* eSha, const char* ePastaRepo,
                              char* sResposta, int* esTamanho);

#ifdef __cplusplus
}
#endif
#endif
