/* Exemplo em C. Compilar: gcc exemplo.c -I../../include -L<pasta da libpe> -lpe -o exemplo */
#include <stdio.h>
#include <stdlib.h>
#include "pe.h"

/* Lê a resposta inteira, mesmo maior que o buffer, pelo PE_UltimoRetorno. */
static char* resposta_inteira(char* buffer, int tamanho_buffer, int tamanho) {
    if (tamanho < tamanho_buffer) return buffer;
    char* maior = malloc(tamanho + 1);
    int t = tamanho + 1;
    PE_UltimoRetorno(maior, &t);
    return maior;
}

int main(int argc, char** argv) {
    if (argc < 4) { fprintf(stderr, "uso: %s <pasta-do-repo> <origem> <destino> [PE.ini]\n", argv[0]); return 2; }
    char buf[64];
    int t = sizeof buf;

    if (PE_Inicializar(argc > 4 ? argv[4] : "") != PE_OK) return 2;
    PE_Versao(buf, &t);
    printf("libpe %s\n", buf);

    t = sizeof buf;  /* buffer pequeno de propósito: a resposta vem pelo PE_UltimoRetorno */
    int r = PE_EsteiraConferir(argv[2], argv[3], "", argv[1], buf, &t);
    if (r < 0) {
        char erro[1024]; t = sizeof erro; PE_UltimoRetorno(erro, &t);
        fprintf(stderr, "erro %d: %s\n", r, erro);
        PE_Finalizar();
        return 2;
    }
    char* json = resposta_inteira(buf, sizeof buf, t);
    printf("%s (%d bytes)\n%s\n", r == PE_OK ? "APROVADO" : "BARRADO", t, json);
    if (json != buf) free(json);
    PE_Finalizar();
    return r;
}
