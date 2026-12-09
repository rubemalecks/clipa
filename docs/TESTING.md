# Testes

## Automáticos

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1     # compila e executa os testes do núcleo
artifacts\bin\Release\Clipa.exe --diagnostics-out diag.txt --capture-test
artifacts\bin\Release\Clipa.exe --selftest-overlay C:\temp\clipa-selftest
```

- `--capture-test`: captura em memória nos dois modos e informa o percentual de pixels não pretos por monitor. Só grava imagem com `--capture-out PASTA`.
- `--selftest-overlay`: abre as sobreposições reais por cerca de 1,5 s, seleciona uma área que cruza a junção dos monitores, desenha anotações, grava `selftest_selecao.png` e `selftest.txt` e cancela.

## Preparação para o teste manual

1. Saia **completamente** do Lightshot e do Flameshot (ícone na bandeja → Sair/Exit). Não é preciso desinstalar.
2. Em Configurações → Acessibilidade → Teclado, confira se "Usar a tecla Print Screen para abrir a captura de tela" está **desativado**. O diagnóstico já indicou "desativada" nesta máquina.
3. Execute `artifacts\bin\Release\Clipa.exe`. Ele inicia em silêncio; só aparece um aviso se Print Screen ou Ctrl+Shift+F9 não puderem ser registrados.
4. Em caso de falha: bandeja → Diagnóstico → Abrir diagnóstico → Copiar, e envie o texto.

## Roteiro manual (preencher PASS/FAIL)

| ID | Como testar | Esperado | Resultado |
|---|---|---|---|
| T02 | Foco e mouse no monitor principal → Print Screen | Os dois monitores congelam e escurecem; seleção normal | PENDENTE |
| T03 | Foco e mouse no monitor secundário (esquerda) → Print Screen | Igual, sem janela de escolha de monitor | PENDENTE |
| T04 | Foco em uma janela de um monitor e mouse no outro (nos dois sentidos) | Os dois monitores disponíveis | PENDENTE |
| T05 | Arrastar do monitor esquerdo ao direito e o inverso | Seleção contínua; o rótulo mostra as dimensões corretas | PENDENTE |
| T06 | (Já é o seu layout: secundário em X negativo) | Recorte correto do lado esquerdo | PENDENTE |
| T10 | Arrastar de baixo para cima e da direita para a esquerda | Retângulo normalizado | PENDENTE |
| T11 | Esc antes de copiar; depois nova captura | Sobreposições somem; a próxima captura funciona | PENDENTE |
| T12 | Apertar Print Screen várias vezes durante a seleção | Uma sessão só, sem travar | PENDENTE |
| T13 | Selecionar, Ctrl+C, colar no Paint e no WhatsApp | Imagem correta, sem barras nem escurecimento | PENDENTE |
| T14 | Ctrl+S → salvar PNG → abrir e conferir as dimensões | Igual ao rótulo da seleção | PENDENTE |
| T15 | Com o Lightshot aberto, iniciar o Clipa | Aviso "Print Screen indisponível"; Ctrl+Shift+F9 e bandeja funcionam | PENDENTE |
| T20 | Abrir o Clipa duas vezes | Mensagem "já está em execução" | PENDENTE |
| T22 | Clique esquerdo no ícone da bandeja e Ctrl+Shift+F9 | Abre a seleção normalmente | PENDENTE |
| E01 | Seta, retângulo, texto, numeração, marcador; Ctrl+Z/Ctrl+Y | Desenhos aparecem na imagem copiada ou salva | PENDENTE |
| E02 | Roda do mouse com uma ferramenta ativa | Espessura muda (indicada no botão de cor) | PENDENTE |
| E03 | Ctrl+S → Cancelar o diálogo | A sessão volta como estava | PENDENTE |
| G01 | Shift+Print Screen com um vídeo tocando → arrastar → gravar 10 s → Shift+Print Screen | Tela não congela; MP4 em `Vídeos\Clipa` com imagem e som do vídeo | PENDENTE |
| G02 | Gravar uma área que atravessa os dois monitores | Vídeo contínuo, sem faixa preta nem deslocamento | PENDENTE |
| G03 | Durante a gravação, conferir o vídeo final | Moldura vermelha e barra NÃO aparecem; cursor aparece | PENDENTE |
| G04 | Configurações → ligar o microfone → gravar falando | Voz e som do PC no mesmo vídeo, sincronizados | PENDENTE |
| G05 | Botão ✕ da barra → Sim | Nenhum arquivo criado | PENDENTE |
| G06 | Gravar 5 minutos a 60 fps | Sem quadros pulados no log (`[gravação] salva: ... pulados`); tamanho razoável | PENDENTE |

Não testados (exigem condições específicas): T07/T08 (escalas e resoluções diferentes, monitor vertical), T09 (monitores desalinhados), T16 (desconectar monitor durante a seleção), T17 (50 ciclos: acompanhar `GDI=`/`USER=` no log), T18 (suspender/retomar), T19 (UAC/DRM).

Log: `%LOCALAPPDATA%\RBTech\Clipa\logs\clipa.log`. Cada fase é registrada: pedido recebido, enumeração, captura, sobreposições, seleção, exportação.
