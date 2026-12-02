<?php
// php -d ffi.enable=1 teste.php <pasta-do-repo>
require __DIR__ . '/LibPE.php';
$repo = $argv[1];
$pe = new LibPE();
echo 'versão ', $pe->versao(), "\n";
$r = $pe->esteiraConferir('dev', 'hml', '', $repo);
assert($r['aprovado'] && $r['veredito'] === 'Promocao') || exit(1);
$r = $pe->esteiraConferir('feat/x', 'main', '', $repo);
(!$r['aprovado'] && $r['veredito'] === 'PulandoAmbiente') || exit(1);
echo 'barrado: ', $r['titulo'], "\n";
try { $pe->esteiraConferir('dev', 'hml', '', '/nao/existe'); exit(1); } catch (ErroPE $e) { $e->getCode() === -10 || exit(1); }
$pe->finalizar();
echo "php ok\n";
