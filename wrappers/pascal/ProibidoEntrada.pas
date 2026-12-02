{ Wrapper Delphi / Lazarus (Free Pascal) da libpe (proibido-ENTRADA).
  LGPL 2.1 ou posterior. Comunidade DevHumilde, sem custo.

  var PE: TLibPE;
  PE := TLibPE.Create('PE.ini');
  try
    Json := PE.EsteiraConferir('hotfix/x', 'main', '', '.', Aprovado);
  finally
    PE.Free;
  end;

  Mesmo costume do ACBrLib: buffer + tamanho, resposta inteira pelo PE_UltimoRetorno. Convenção cdecl em todas as
  plataformas. }
unit ProibidoEntrada;

{$IFDEF FPC}{$mode delphi}{$H+}{$ENDIF}

interface

uses SysUtils;

const
{$IFDEF MSWINDOWS}
  CLibPE = 'libpe.dll';
{$ELSE}{$IFDEF DARWIN}
  CLibPE = 'libpe.dylib';
{$ELSE}
  CLibPE = 'libpe.so';
{$ENDIF}{$ENDIF}
  PE_OK = 0;
  PE_BARRADO = 1;

function PE_Inicializar(const eArqConfig: PAnsiChar): Integer; cdecl; external CLibPE;
function PE_Finalizar: Integer; cdecl; external CLibPE;
function PE_Nome(sNome: PAnsiChar; var esTamanho: Integer): Integer; cdecl; external CLibPE;
function PE_Versao(sVersao: PAnsiChar; var esTamanho: Integer): Integer; cdecl; external CLibPE;
function PE_UltimoRetorno(sMensagem: PAnsiChar; var esTamanho: Integer): Integer; cdecl; external CLibPE;
function PE_ConfigLerValor(const eSessao, eChave: PAnsiChar; sValor: PAnsiChar; var esTamanho: Integer): Integer; cdecl; external CLibPE;
function PE_ConfigGravarValor(const eSessao, eChave, eValor: PAnsiChar): Integer; cdecl; external CLibPE;
function PE_ConfigGravar(const eArqConfig: PAnsiChar): Integer; cdecl; external CLibPE;
function PE_EsteiraConferir(const eOrigem, eDestino, eSha, ePastaRepo: PAnsiChar; sResposta: PAnsiChar; var esTamanho: Integer): Integer; cdecl; external CLibPE;

type
  EErroPE = class(Exception)
  public
    Codigo: Integer;
  end;

  TLibPE = class
  private
    function Checar(Codigo: Integer): Integer;
    function LerResposta(Buffer: AnsiString; Tamanho, TamanhoBuffer: Integer): string;
  public
    constructor Create(const ArqConfig: string = '');
    destructor Destroy; override;
    function Versao: string;
    function ConfigLer(const Sessao, Chave: string): string;
    procedure ConfigGravarValor(const Sessao, Chave, Valor: string);
    procedure ConfigGravar(const ArqConfig: string = '');
    { Devolve o JSON da resposta; Aprovado = False quando a regra barrou (não é exceção). }
    function EsteiraConferir(const Origem, Destino, Sha, PastaRepo: string; out Aprovado: Boolean): string;
  end;

implementation

const TamanhoPadrao = 1024;

function U(const S: string): UTF8String;
begin
  Result := UTF8String(S);
end;

function DeUtf8(const S: AnsiString): string;
begin
{$IFDEF FPC}
  Result := S; { Lazarus: string já é UTF-8 }
{$ELSE}
  Result := UTF8ToString(RawByteString(S));
{$ENDIF}
end;

constructor TLibPE.Create(const ArqConfig: string);
begin
  inherited Create;
  Checar(PE_Inicializar(PAnsiChar(U(ArqConfig))));
end;

destructor TLibPE.Destroy;
begin
  PE_Finalizar;
  inherited;
end;

function TLibPE.Checar(Codigo: Integer): Integer;
var
  B: AnsiString;
  T: Integer;
  E: EErroPE;
begin
  if Codigo < 0 then
  begin
    SetLength(B, 4096);
    T := 4096;
    PE_UltimoRetorno(PAnsiChar(B), T);
    E := EErroPE.CreateFmt('libpe %d: %s', [Codigo, LerResposta(B, T, 4096)]);
    E.Codigo := Codigo;
    raise E;
  end;
  Result := Codigo;
end;

function TLibPE.LerResposta(Buffer: AnsiString; Tamanho, TamanhoBuffer: Integer): string;
begin
  if Tamanho >= TamanhoBuffer then
  begin { cortou: a resposta inteira está no último retorno }
    SetLength(Buffer, Tamanho + 1);
    Tamanho := Tamanho + 1;
    PE_UltimoRetorno(PAnsiChar(Buffer), Tamanho);
  end;
  Result := DeUtf8(Copy(Buffer, 1, Tamanho));
end;

function TLibPE.Versao: string;
var B: AnsiString; T: Integer;
begin
  SetLength(B, TamanhoPadrao); T := TamanhoPadrao;
  Checar(PE_Versao(PAnsiChar(B), T));
  Result := LerResposta(B, T, TamanhoPadrao);
end;

function TLibPE.ConfigLer(const Sessao, Chave: string): string;
var B: AnsiString; T: Integer;
begin
  SetLength(B, TamanhoPadrao); T := TamanhoPadrao;
  Checar(PE_ConfigLerValor(PAnsiChar(U(Sessao)), PAnsiChar(U(Chave)), PAnsiChar(B), T));
  Result := LerResposta(B, T, TamanhoPadrao);
end;

procedure TLibPE.ConfigGravarValor(const Sessao, Chave, Valor: string);
begin
  Checar(PE_ConfigGravarValor(PAnsiChar(U(Sessao)), PAnsiChar(U(Chave)), PAnsiChar(U(Valor))));
end;

procedure TLibPE.ConfigGravar(const ArqConfig: string);
begin
  Checar(PE_ConfigGravar(PAnsiChar(U(ArqConfig))));
end;

function TLibPE.EsteiraConferir(const Origem, Destino, Sha, PastaRepo: string; out Aprovado: Boolean): string;
var B: AnsiString; T, R: Integer;
begin
  SetLength(B, TamanhoPadrao); T := TamanhoPadrao;
  R := Checar(PE_EsteiraConferir(PAnsiChar(U(Origem)), PAnsiChar(U(Destino)), PAnsiChar(U(Sha)),
    PAnsiChar(U(PastaRepo)), PAnsiChar(B), T));
  Aprovado := R = PE_OK;
  Result := LerResposta(B, T, TamanhoPadrao);
end;

end.
