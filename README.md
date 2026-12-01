# Auditoria da esteira

Escrito só pelo workflow `Auditoria`. Uma linha por entrada em dev, hml ou main, em `auditoria/AAAA.jsonl`.
Cada linha tem `hash_anterior` e `hash` = sha256(hash_anterior + linha sem o campo hash, chaves ordenadas).
Mexer em qualquer linha quebra a cadeia dali para frente. A branch não aceita force push nem pode ser apagada.
