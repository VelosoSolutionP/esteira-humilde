// Pacote pe: wrapper Go (cgo) da libpe (proibido-ENTRADA). LGPL 2.1 ou posterior. Comunidade DevHumilde, sem custo.
//
//	lib, err := pe.Abrir("PE.ini")      // CGO_LDFLAGS="-L<pasta da libpe>" go build
//	defer lib.Fechar()
//	r, err := lib.EsteiraConferir("hotfix/x", "main", "", ".")
package pe

/*
#cgo CFLAGS: -I${SRCDIR}/../../include
#cgo LDFLAGS: -lpe
#include <stdlib.h>
#include "pe.h"
*/
import "C"

import (
	"encoding/json"
	"fmt"
	"sync"
	"unsafe"
)

const (
	OK      = 0
	Barrado = 1
)

// Erro de uma função da libpe (código negativo), com a mensagem de PE_UltimoRetorno.
type Erro struct {
	Codigo   int
	Mensagem string
}

func (e *Erro) Error() string { return fmt.Sprintf("libpe %d: %s", e.Codigo, e.Mensagem) }

// Resultado de PE_EsteiraConferir.
type Resultado struct {
	Aprovado bool     `json:"aprovado"`
	Veredito string   `json:"veredito"`
	Titulo   string   `json:"titulo"`
	Mensagem string   `json:"mensagem"`
	Correcao string   `json:"correcao"`
	Commits  []string `json:"commits"`
}

// Lib: uma por processo (a libpe guarda o estado), protegida por mutex.
type Lib struct{ mu sync.Mutex }

func cstr(s string) (*C.char, func()) {
	c := C.CString(s)
	return c, func() { C.free(unsafe.Pointer(c)) }
}

func Abrir(arqConfig string) (*Lib, error) {
	c, liberar := cstr(arqConfig)
	defer liberar()
	l := &Lib{}
	if err := l.checar(C.PE_Inicializar(c)); err != nil {
		return nil, err
	}
	return l, nil
}

func (l *Lib) Fechar() { C.PE_Finalizar() }

func (l *Lib) Versao() (string, error) {
	return l.texto(func(b *C.char, t *C.int) C.int { return C.PE_Versao(b, t) })
}

func (l *Lib) ConfigLer(sessao, chave string) (string, error) {
	s, ls := cstr(sessao)
	defer ls()
	k, lk := cstr(chave)
	defer lk()
	return l.texto(func(b *C.char, t *C.int) C.int { return C.PE_ConfigLerValor(s, k, b, t) })
}

func (l *Lib) ConfigGravarValor(sessao, chave, valor string) error {
	s, ls := cstr(sessao)
	defer ls()
	k, lk := cstr(chave)
	defer lk()
	v, lv := cstr(valor)
	defer lv()
	return l.checar(C.PE_ConfigGravarValor(s, k, v))
}

// EsteiraConferir: barrado não é erro, veja Resultado.Aprovado.
func (l *Lib) EsteiraConferir(origem, destino, sha, pastaRepo string) (*Resultado, error) {
	o, lo := cstr(origem)
	defer lo()
	d, ld := cstr(destino)
	defer ld()
	s, ls := cstr(sha)
	defer ls()
	p, lp := cstr(pastaRepo)
	defer lp()
	texto, err := l.texto(func(b *C.char, t *C.int) C.int { return C.PE_EsteiraConferir(o, d, s, p, b, t) })
	if err != nil {
		return nil, err
	}
	var r Resultado
	if err := json.Unmarshal([]byte(texto), &r); err != nil {
		return nil, err
	}
	return &r, nil
}

func (l *Lib) texto(chamar func(*C.char, *C.int) C.int) (string, error) {
	l.mu.Lock()
	defer l.mu.Unlock()
	tamanho := 1024
	b := (*C.char)(C.malloc(C.size_t(tamanho)))
	defer func() { C.free(unsafe.Pointer(b)) }()
	t := C.int(tamanho)
	if err := l.checar(chamar(b, &t)); err != nil {
		return "", err
	}
	if int(t) >= tamanho { // cortou: a resposta inteira está no último retorno
		tamanho = int(t) + 1
		C.free(unsafe.Pointer(b))
		b = (*C.char)(C.malloc(C.size_t(tamanho)))
		t = C.int(tamanho)
		C.PE_UltimoRetorno(b, &t)
	}
	return C.GoStringN(b, C.int(min(int(t), tamanho-1))), nil
}

func (l *Lib) checar(codigo C.int) error {
	if codigo >= 0 {
		return nil
	}
	b := (*C.char)(C.malloc(4096))
	defer C.free(unsafe.Pointer(b))
	t := C.int(4096)
	C.PE_UltimoRetorno(b, &t)
	return &Erro{Codigo: int(codigo), Mensagem: C.GoStringN(b, C.int(min(int(t), 4095)))}
}
