# Status

**Versão:** 0.5.1 (2026-12-08): atalho opcional na área de trabalho no instalador. 0.5.0: atualização pelo próprio programa e OCR com dicionário (D016); 0.4.0 trouxe OCR (D014) e a opção de assumir o Print Screen (D015)

## Concluído

- **Etapa A:**
  - manifesto PerMonitorV2, instância única, bandeja, log rotativo;
  - atalhos globais Print Screen e Ctrl+Shift+F9 via `RegisterHotKey`;
  - diagnóstico (janela, `--diagnostics` e `--diagnostics-out`);
  - captura GDI do desktop virtual.
- **Etapa B:**
  - uma sobreposição por monitor, todas com a mesma imagem congelada;
  - seleção em pixels físicos globais, atravessando monitores;
  - alças, mover, setas do teclado e dimensões em pixels;
  - cancelamento por Esc, botão direito ou Alt+F4.
- **Etapa C (parcial):** copiar (bitmap + PNG), salvar PNG/JPEG com diálogo, barras de ferramentas e ações.
- **Editor (antecipado, ver D006):** lápis, linha, seta, retângulo, elipse, marcador, texto, numeração, ocultar, cores, espessura, desfazer/refazer.
- **Gravação de tela (antecipada, ver D012):** Shift+Print Screen, seleção ao vivo, MP4 H.264 + AAC com áudio do sistema (padrão) e microfone (opcional), barra de controle excluída da captura, tela de Configurações.
- **Testes:** 35 testes do núcleo, todos aprovados.

## Verificado nesta máquina (2 monitores, Windows 11 26H2)

Topologia: monitor 1 `\\.\DISPLAY7` em [-1920,0 → 0,1080) a 60 Hz; monitor 2 `\\.\DISPLAY6` (principal) em [0,0 → 1920,1080) a 144 Hz; ambos a 100%.

- Desktop virtual 3840x1080 confere com `SM_*VIRTUALSCREEN`. DPI PerMonitorV2 ativo.
- Captura nos dois modos: 100% de pixels não pretos nos dois monitores (85 ms e 47 ms).
- Autoteste de sobreposição (`--selftest-overlay`): janelas posicionadas exatamente nos limites físicos de cada monitor. Seleção [-300,200 → 400,600) cruzando os monitores exportada com 700x400 px e anotações renderizadas.

- Gravação (`--record-test`): 1280x720 a 30 fps, codificador H.264 por hardware, 4 s → 121 quadros, 0 pulados, captura média 7–10 ms por quadro, áudio AAC com 3,97 s (sistema) e também com microfone. Quadro decodificado conferido: orientação e cores corretas.
- Interface da gravação (`--selftest-recording-ui`): escurecimento ao vivo nos dois monitores (brilho médio 34,5 → 19,8); moldura e barra ficam fora da captura (brilho igual ao da tela sem elas).

Esses testes foram automáticos, sem interação humana. **Não substituem a homologação manual.**

## Pendente: homologação manual pelo usuário

Roteiro em `docs/TESTING.md`. Pontos de atenção:
- **Lightshot.exe estava em execução** durante o diagnóstico. Ele provavelmente ocupa a tecla Print Screen. Saia do Lightshot (bandeja → Exit) antes de testar.
- Testar Print Screen, Ctrl+Shift+F9 e o clique na bandeja, com o foco e o mouse em cada monitor (T02–T05).
- Colar em Paint e no WhatsApp Desktop (T13).

## Próximo passo

- **Instalador (D013):** gerado por `scripts/publish.ps1`. Instalação e desinstalação testadas em pasta temporária sem registro (`/silent /noregister /dir=...`); a gravação no registro (início com o Windows, Aplicativos instalados) e o atalho do menu Iniciar dependem da primeira instalação real pelo usuário.

1. Usuário executa o roteiro de `docs/TESTING.md` e informa os resultados.
2. Corrigir o que falhar.
3. Implementar o restante da Etapa C:
   - configurações JSON: atalho, pasta padrão, inicialização com o Windows opt-in;
   - pacote ZIP + SHA-256;
   - README de solução de problemas.
