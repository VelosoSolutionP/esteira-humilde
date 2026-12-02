package pe

import (
	"os"
	"testing"
)

// PE_REPO=<repo de wrappers/repo-de-teste.sh> CGO_LDFLAGS=-L<libpe> LD_LIBRARY_PATH=<libpe> go test ./...
func TestEsteira(t *testing.T) {
	repo := os.Getenv("PE_REPO")
	if repo == "" {
		t.Skip("defina PE_REPO")
	}
	lib, err := Abrir("")
	if err != nil {
		t.Fatal(err)
	}
	defer lib.Fechar()
	r, err := lib.EsteiraConferir("dev", "hml", "", repo)
	if err != nil || !r.Aprovado || r.Veredito != "Promocao" {
		t.Fatalf("dev->hml: %+v %v", r, err)
	}
	r, err = lib.EsteiraConferir("feat/x", "main", "", repo)
	if err != nil || r.Aprovado || r.Veredito != "PulandoAmbiente" || len(r.Commits) == 0 {
		t.Fatalf("feat/x->main: %+v %v", r, err)
	}
	if _, err = lib.EsteiraConferir("dev", "hml", "", "/nao/existe"); err == nil {
		t.Fatal("devia falhar")
	} else if e, ok := err.(*Erro); !ok || e.Codigo != -10 {
		t.Fatalf("erro inesperado: %v", err)
	}
}
