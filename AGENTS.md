# RBShot — AGENTS.md

> Instruções de desenvolvimento para agentes de programação (Claude Code, Codex e similares).
> Produto: RBShot | Marca: RBTech Soluções | Plataforma: Windows | Idioma da interface: pt-BR.

## 1. Missão do projeto

Construir um aplicativo desktop leve de captura e anotação de tela, inspirado na praticidade do Lightshot e nas ferramentas do Flameshot, sem copiar seus códigos, marcas ou interfaces literalmente. O aplicativo deve funcionar integralmente offline, sem conta, servidor, telemetria ou serviço externo.

O problema real que motivou o projeto: em um Windows 11 com dois monitores, Flameshot solicita a escolha do monitor; ao desativar essa escolha, a captura no monitor secundário falha. O Lightshot também apresentou falhas. A origem ainda não foi identificada: pode estar no atalho, no foco, na captura, no DPI ou em outro componente do Windows. Não assumir que trocar de aplicativo por si só resolverá o problema.

**Requisito inegociável:** pressionar Print Screen e poder selecionar uma área de qualquer monitor imediatamente, inclusive uma região que atravesse dois monitores, sem diálogo de seleção de tela e independentemente do monitor principal, da posição do mouse ou da janela que possui foco.

## 2. Como o agente deve trabalhar

- Inspecionar o repositório e o ambiente antes de criar arquivos. Se vazio, inicializar a solução. Preservar alterações existentes do usuário.
- Ler este documento integralmente. No Claude Code, criar um `CLAUDE.md` na raiz com a importação `@AGENTS.md` caso não exista; se existir, integrar sem apagar as instruções atuais.
- Implementar de fato, não apenas descrever código ou gerar protótipos visuais. Trabalhar por entregas pequenas, testáveis e compiláveis.
- Priorizar a captura e os testes de monitores antes de adicionar ferramentas de edição ou refinar o visual.
- Não bloquear o progresso com perguntas sobre decisões reversíveis. Registrar premissas em `docs/DECISIONS.md`. Solicitar aprovação apenas para mudanças relevantes de escopo, instalação de componentes externos, ações administrativas, alterações do sistema ou remoção de programas.
- Não desinstalar Flameshot ou Lightshot, não modificar registro nem configurações do Windows sem autorização. Para testes, orientar o usuário a sair completamente desses programas.
- Usar documentação oficial para APIs e dependências. Não inventar métodos, versões, resultados de testes ou funcionalidades concluídas.
- Ao fim de cada etapa, informar arquivos alterados, comandos executados, resultado de build/testes, limitações e roteiro de validação manual. Atualizar `docs/STATUS.md` com o próximo passo.
- Não declarar homologação de captura em múltiplos monitores com base apenas em testes unitários ou execução em VM de monitor único. A homologação deve ocorrer no PC do usuário.

## 3. Stack e decisões iniciais

| Componente | Escolha inicial |
|---|---|
| Plataforma | Windows 11 x64; Windows 10 como compatibilidade secundária a validar |
| Linguagem | C# |
| Runtime | .NET 10 LTS (`net10.0-windows`), salvo incompatibilidade comprovada |
| Interface | WPF, XAML, recursos de tema próprios |
| Interoperabilidade | Win32 via P/Invoke; WinForms apenas se necessário para `NotifyIcon` |
| Captura inicial | GDI / BitBlt com `SRCCOPY` e teste de `CAPTUREBLT` |
| DPI | PerMonitorV2 declarado no manifesto antes de qualquer HWND |
| Configurações | JSON local em `%LOCALAPPDATA%\RBTech\RBShot` |
| Testes | xUnit ou framework equivalente, com testes de geometria independentes da UI |
| Distribuição | EXE x64 self-contained, inicialmente portátil; instalador opcional depois |

Evitar Electron, Chromium, banco de dados, processos auxiliares, serviços Windows, drivers e dependências nativas de terceiros no MVP. Não exigir administrador para execução normal. SQLite só se um histórico persistente for aprovado posteriormente. DXGI Desktop Duplication ou Windows Graphics Capture são alternativas futuras, não pré-requisitos. Escolha técnica proposta neste documento: validar GDI primeiro e só trocar o backend mediante evidência de incompatibilidade ou desempenho inadequado.

## 4. Escopo do MVP (v1.0)

- Executar em segundo plano, com ícone na bandeja e instância única por sessão de usuário.
- Atalho global Print Screen, configurável; alternativa inicial Ctrl+Shift+F9, se disponível.
- Menu da bandeja: Capturar região, Capturar tela inteira, Configurações, Diagnóstico, Sobre e Sair.
- Capturar todos os monitores em uma sessão única, congelando a imagem antes de exibir a interface de recorte.
- Selecionar região retangular, arrastar entre monitores, ajustar por alças, mover a seleção e cancelar com Esc.
- Mostrar dimensões reais da seleção em pixels.
- Copiar para a área de transferência e salvar PNG; JPEG opcional, sem comprometer a entrega.
- Configurar inicialização com Windows (opt-in), pasta padrão, atalho e ações básicas.
- Liberar recursos após cada captura. Não gravar imagens automaticamente por padrão.

Não implementar na v1.0: OCR, histórico persistente, IA, upload, compartilhamento por link, captura com rolagem, gravação de vídeo, GIF, sincronização, plugins ou atualização automática. Nenhum desses recursos pode atrasar a validação do problema original.

## 5. Arquitetura proposta

```text
RBShot/
├── AGENTS.md
├── CLAUDE.md
├── README.md
├── RBShot.sln
├── src/
│   ├── RBShot.App/                  # WPF, tray, janelas, configuração
│   │   ├── App.xaml
│   │   ├── app.manifest
│   │   ├── Views/
│   │   ├── ViewModels/
│   │   ├── Themes/
│   │   └── Services/
│   ├── RBShot.Core/                 # modelos e regras puras, sem WPF
│   │   ├── Geometry/
│   │   ├── Selection/
│   │   └── Contracts/
│   └── RBShot.Windows/              # Win32, monitores, atalhos, GDI
│       ├── Interop/
│       ├── Capture/
│       ├── Display/
│       └── Hotkeys/
├── tests/RBShot.Core.Tests/
├── docs/
│   ├── ARCHITECTURE.md
│   ├── DECISIONS.md
│   ├── STATUS.md
│   └── TESTING.md
└── scripts/
    ├── build.ps1
    └── publish.ps1
```

A estrutura é uma proposta, não obrigação de criar projetos vazios. Manter responsabilidades separadas e evitar dependências circulares. O núcleo não deve depender da UI ou de Win32. Contratos sugeridos: `IScreenCaptureService`, `IDisplayService`, `IHotkeyService`, `IClipboardService`, `ISettingsService`. O orquestrador `CaptureSession` controla o estado; janelas não controlam a captura independentemente.

## 6. Núcleo técnico: múltiplos monitores

### 6.1. Sistema de coordenadas

- Enumerar monitores ativos via `EnumDisplayMonitors` e `GetMonitorInfo` (`rcMonitor`, não apenas `rcWork`).
- Calcular o retângulo virtual como união de todos os monitores; conferir com `SM_XVIRTUALSCREEN`, `SM_YVIRTUALSCREEN`, `SM_CXVIRTUALSCREEN`, `SM_CYVIRTUALSCREEN` sob contexto DPI apropriado.
- Coordenadas globais são **pixels físicos inteiros com sinal**. Monitores posicionados à esquerda/acima do principal podem ter X/Y negativos.
- Não usar `PrimaryScreenWidth/Height` como dimensão do desktop. Não assumir que o principal está à esquerda, nem que todos os monitores usam mesma escala ou resolução.
- Usar `GetCursorPos` em contexto DPI-aware, ou `GetPhysicalCursorPos` conforme necessário, para manter seleção em coordenadas físicas globais.
- WPF usa DIPs; converter apenas nos limites entre a UI e o modelo. Usar DPI/transformação de cada janela/monitor, nunca um fator global. `GetDpiForWindow` e transformações WPF ajudam; tratar `WM_DPICHANGED`.
- Retângulos com limites direito/inferior exclusivos: largura = right − left; altura = bottom − top. Normalizar seleções em qualquer direção e limitar ao desktop virtual.
- Exemplo: monitor esquerdo de 1920 px começa em X=-1920. Para seleção em X=-500 e origem virtual -1920, o X no bitmap virtual é 1420. Aplicar a mesma regra ao Y.
- Layouts com espaços vazios entre monitores devem preencher esses pixels com cor neutra (preto) na imagem final; não inventar conteúdo. Ignorar início de seleção em áreas sem monitor.

### 6.2. Captura antes da sobreposição

1. Receber a ação de captura e adquirir trava de sessão única.
2. Enumerar monitores e registrar a topologia, DPI, origem e tamanho.
3. Garantir que nenhuma janela de captura, menu próprio ou overlay anterior esteja visível na imagem. Aguardar conclusão da ocultação/composição se necessário, sem atraso fixo desnecessário.
4. Capturar o desktop virtual em memória com GDI (DC do desktop, bitmap/DIB compatível e `BitBlt`). Inicializar áreas sem monitor em preto e tratar composição por monitor se o backend de desktop único falhar em alguma configuração.
5. Verificar retornos Win32 e dimensões; se a captura falhar, não abrir overlay com imagem inválida. Apresentar erro acionável e liberar a sessão.
6. Criar um overlay por monitor usando a **mesma imagem congelada e o mesmo estado de seleção**. A sobreposição deve cobrir os limites físicos completos, inclusive barra de tarefas, sem abrir diálogo do Windows de seleção de tela.
7. Recortar/exportar a partir do bitmap original, não da tela escurecida, nem de uma captura refeita após a seleção.

Gerenciar corretamente `GetDC`/`ReleaseDC`, `CreateCompatibleDC`/`DeleteDC`, `SelectObject` (restaurar o anterior), bitmaps/`DeleteObject` e buffers. Usar `SafeHandle` quando adequado e `try/finally` onde necessário. Não acumular cópias integrais dos bitmaps em cada overlay; reutilizar fontes ou vistas/recortes conforme o desenho. Validar formato de pixel e alpha (GDI pode não produzir alpha válido); garantir saída opaca onde aplicável.

### 6.3. Overlays coordenados

Preferir uma janela sem borda por monitor, `Topmost`, sem ícone na barra de tarefas, com posicionamento Win32 em coordenadas físicas via `SetWindowPos` e conversão local para DIPs. Não tratar uma janela WPF estendida sobre todos os monitores de DPI diferentes como solução padrão.

- Todos os overlays são partes de uma única sessão e exibem a fatia correspondente da imagem congelada. Escurecer o exterior da seleção; revelar a região selecionada sem alterar o bitmap original.
- Apenas um coordenador decide início, atualização e término de seleção; todos os overlays redesenham a interseção da seleção global com seus limites.
- Implementar captura de mouse durante o arrasto e acompanhar posição global mesmo ao passar de um overlay para outro. Usar eventos/captura WPF/Win32 e, se necessário, polling curto restrito à sessão de arrasto; nenhum monitor deve depender de receber seu próprio MouseMove para atualizar a seleção.
- Tratar perda de captura de mouse, Esc, Alt+Tab, mudanças de topologia e exceções sem deixar janelas bloqueando a tela. Foco de teclado em uma janela coordenadora; abrir demais overlays sem roubar foco sucessivamente.
- Seleção pode começar no monitor 2 e terminar no 1 (ou o inverso). O fim do arrasto exibe toolbar próxima à seleção, dentro da área útil do monitor apropriado.
- Se houver mudança de resolução, DPI, conexão/desconexão de monitor durante a sessão, cancelar com segurança e permitir uma nova captura com a topologia atualizada.

### 6.4. Estados e concorrência

`Idle → Capturing → Selecting → Editing/Selected → Exporting → Idle`

Esc/erro pode sair de qualquer estado ativo e retornar a `Idle` após limpeza. Atalho durante uma sessão não abre uma segunda. Todas as operações de UI e clipboard devem respeitar o dispatcher STA. Operações pesadas podem rodar em worker, sem bloquear indefinidamente a UI, com descarte seguro em caso de cancelamento. Não criar threads que continuem capturando sem ação explícita do usuário.

## 7. Atalho global e diagnóstico da falha original

- Usar `RegisterHotKey` e `WM_HOTKEY` em HWND dedicado (pode ser uma janela de mensagens), com `VK_SNAPSHOT` para Print Screen e `MOD_NOREPEAT` quando aplicável.
- Conferir o retorno de registro e `Marshal.GetLastWin32Error()` imediatamente em caso de falha. Registrar/desregistrar atalhos corretamente no ciclo de vida do aplicativo. Evitar registrar combinações reservadas pelo sistema.
- Se Print Screen não puder ser registrado ou não for entregue, manter captura via bandeja e testar o atalho alternativo. Não declarar sucesso apenas porque a configuração foi salva.
- Orientar o usuário a verificar: Configurações → Acessibilidade → Teclado → opção de usar Print Screen para abrir captura de tela. Solicitar desativação manual, se necessário; sair de outros capturadores. Não mudar automaticamente.
- Não implementar hook global de teclado no MVP. Somente considerar `WH_KEYBOARD_LL` após documentar por que `RegisterHotKey` não atende e obter aprovação; jamais registrar conteúdo digitado.
- Registrar eventos de diagnóstico separados: pedido recebido, enumeração, backend de captura, sucesso/erro, overlays criados, seleção iniciada/finalizada e exportação. Assim fica claro se a falha ocorre antes ou depois da captura.
- Oferecer modo `--diagnostics` ou tela equivalente com versão do Windows/app, runtime, monitores (coordenadas, tamanho, escala), registro dos atalhos, última falha e duração das fases. Não guardar nomes de janelas, conteúdo da tela, clipboard ou teclas digitadas.
- Teste de isolamento no PC real: acionar captura pela bandeja, por Print Screen e por atalho alternativo, primeiro no monitor 1 e depois no monitor 2, com uma janela comum em foco. Se bandeja/atalho alternativo funcionarem e Print Screen falhar, investigar conflito de atalho; se todos falharem apenas no secundário, investigar captura/posicionamento/DPI. Não confundir hipótese com diagnóstico confirmado.

## 8. Experiência de uso e identidade visual

Interface discreta, estilo utilitário de desktop: azul RBTech como destaque, cinza neutro, suporte ao tema escuro e contraste legível. Segoe UI ou fonte nativa do Windows. Ícones simples com licença compatível. Evitar gradientes chamativos, cards excessivos, textos promocionais e animações que atrasem a captura.

Fluxo: Print Screen → desktop congelado em todos os monitores → arrastar área → ajustar → copiar/salvar → voltar ao trabalho. Nenhuma janela principal deve abrir para uma captura comum.

Atalhos sugeridos durante sessão:

| Tecla | Ação |
|---|---|
| Esc | Cancelar e fechar todas as sobreposições |
| Ctrl+C | Copiar região selecionada |
| Ctrl+S | Salvar região selecionada |
| Enter | Confirmar e copiar (após seleção válida) |
| Ctrl+Z / Ctrl+Y | Desfazer/refazer anotações (v1.1) |

A barra compacta do MVP contém Copiar, Salvar e Cancelar. Exibir dimensões em pixels próximos ao retângulo. Botões com tooltips, foco acessível e tamanho adequado ao DPI. Não abrir diálogos desnecessários para copiar. Para salvar com diálogo, suspender os overlays de modo que não impeçam a interação; restaurar a sessão ao cancelar o diálogo ou cancelar de modo previsível, documentando a escolha.

## 9. Exportação, configurações e privacidade

- Clipboard: publicar bitmap compatível e, se viável, formato PNG adicional; manter os dados após o fechamento da sessão com a API apropriada. Tratar clipboard temporariamente ocupado com tentativas limitadas e mensagem de erro clara. Validar colagem em Paint, WhatsApp Desktop e outro aplicativo comum.
- Arquivos: PNG sem perda como padrão. Nome `RBShot_yyyy-MM-dd_HH-mm-ss-fff.png`, prevenir sobrescrita silenciosa. Manter pixels originais, sem redimensionar pelo DPI da UI. JPEG opcional com qualidade configurável.
- Configuração JSON versionada, escrita atômica, defaults seguros e recuperação de arquivo inválido. Inicialização automática desligada por padrão, ativável pelo usuário (mecanismo por usuário, reversível, sem privilégios administrativos).
- Nenhum upload, rede, telemetria, captura periódica ou persistência automática de imagens. Não persistir imagens em arquivos temporários se for possível mantê-las em memória. Logs locais rotativos, limitados e sem conteúdo capturado. Não prometer eliminação de rastros mantidos pelo Windows ou por aplicativos de destino (por exemplo, histórico do clipboard).
- Respeitar limitações de desktop seguro, UAC, tela bloqueada, DRM/proteção de conteúdo e outras superfícies indisponíveis. Não tentar contornar proteção; informar a limitação quando identificável. HDR, jogos em tela cheia exclusiva, RDP e múltiplas GPUs exigem testes específicos e podem requerer outro backend.

## 10. Roadmap após homologação da v1.0

### v1.1 — Editor rápido

Adicionar linha, seta, retângulo, elipse, desenho livre, texto, marcador, numeração sequencial, pixelização/desfoque, seleção de cor e espessura, undo/redo e fixar imagem em janela independente. Manter anotações vetoriais não destrutivas enquanto editáveis; renderizar na resolução física da imagem ao exportar. Para ocultar informação sensível, oferecer preenchimento sólido opaco e não incluir a imagem original nos metadados/formatos exportados. Desfoque e pixelização não garantem anonimização. WebP pode ser adicionado mediante encoder/licença adequada.

### v1.2 — Produtividade

OCR local (avaliar recursos do Windows ou biblioteca offline), histórico opcional com consentimento, limite de armazenamento, exclusão e busca. SQLite apenas se houver justificativa. Atalhos adicionais e preferências de edição.

### v1.3 — Captura avançada

Captura de janela, captura com atraso, rolagem (avaliar viabilidade por aplicativo). Avaliar DXGI/WGC para cenários em que GDI não atende, preservando os mesmos contratos e experiência sem seletor de monitor.

### v1.4 — Gravação

Avaliar gravação de região e GIF, codecs, áudio opcional e desempenho. Requer aprovação de escopo; não implementar antecipadamente.

## 11. Plano de execução obrigatório

### Etapa A — Diagnóstico e esqueleto

Criar solução, manifesto PerMonitorV2, logging local, instância única, tray e serviço de atalhos. Implementar diagnóstico e captura simples de desktop virtual, com exportação explícita para PNG para verificar resolução e coordenadas. Executar build e testes. Entregar um executável de teste se o ambiente Windows permitir.

**Gate A:** validar no PC do usuário que captura via bandeja funciona nos dois monitores; testar Print Screen e alternativa separadamente. Registrar os resultados reais antes de afirmar que a falha está corrigida. Se o PC não estiver acessível, marcar como pendente e fornecer o procedimento.

### Etapa B — Seleção multimonitor

Implementar `CaptureSession`, overlays por monitor, seleção em pixels globais, normalização, movimentação/alças, dimming, dimensões e cancelamento. Escrever testes unitários das transformações e recortes. Realizar validação manual cruzando monitores e usando diferentes escalas.

**Gate B:** usuário confirma seleção no monitor secundário e entre monitores sem seletor. Se a implementação falhar, corrigir antes de expandir recursos.

### Etapa C — Exportação e usabilidade

Implementar clipboard, PNG, toolbar, configurações, atalhos configuráveis, mensagens de erro, inicialização opcional e publicação portátil. Testar cancelamento, repetição, conflito de atalho e mudança de monitores. Atualizar README e documentação de solução de problemas.

**Gate C:** cumprir critérios de aceite do MVP. Só então considerar o roadmap de edição.

## 12. Matriz de testes e critérios de aceite

Registrar resultado esperado, resultado observado, versão, topologia e status (PASS/FAIL/PENDENTE). Testes físicos dependem do equipamento disponível; não alterar escala/resolução do usuário sem autorização.

| ID | Cenário | Resultado esperado |
|---|---|---|
| T01 | Um monitor, Print Screen | Overlay e recorte sem seletor |
| T02 | Dois monitores, foco/mouse no principal | Seleção normal |
| T03 | Foco e mouse no secundário | Seleção normal, sem janela de escolha |
| T04 | Foco no principal, mouse no secundário (e vice-versa) | Ambos os monitores disponíveis |
| T05 | Arrastar de um monitor ao outro, nos dois sentidos | Recorte contínuo, dimensão correta |
| T06 | Secundário à esquerda/acima do principal | Coordenadas negativas tratadas |
| T07 | Monitores em 100% e 125%/150% | Overlay alinhado pixel a pixel; sem corte deslocado |
| T08 | Resoluções diferentes e monitor vertical | Captura e posicionamento corretos |
| T09 | Monitores desalinhados com áreas vazias | Áreas vazias pretas; sem exceção |
| T10 | Arrastar de baixo para cima/direita para esquerda | Retângulo normalizado |
| T11 | Esc em qualquer etapa antes de exportar | Overlays removidos, captura seguinte funciona |
| T12 | Print Screen repetidamente durante captura | Sessão única, sem travamento |
| T13 | Copiar e colar após encerrar overlay | Imagem correta, sem toolbar/dimming |
| T14 | Salvar PNG, abrir e comparar dimensões | Pixels e dimensões corretos |
| T15 | Atalho ocupado por outro app | Erro claro; bandeja e alternativa disponíveis |
| T16 | Desconectar monitor ou mudar DPI durante seleção | Cancelamento seguro ou tratamento validado |
| T17 | 50 capturas sucessivas e cancelamentos | Sem crescimento contínuo de handles/memória |
| T18 | Suspender/retomar Windows | Próxima captura reenumera monitores e funciona |
| T19 | UAC/DRM/desktop seguro | Sem tentativa de burlar; falha tratada quando possível |
| T20 | Aplicativo iniciado duas vezes | Uma instância por sessão; sem conflito próprio |
| T21 | Clipboard ocupado / pasta sem permissão | Erro acionável e possibilidade de nova tentativa |
| T22 | Captura pelo tray e atalho alternativo | Funcionamento independente de Print Screen |

Testes unitários mínimos: união de monitores, origens negativas, retângulos normalizados, interseção/clamping, mapeamento bitmap/global, limites exclusivos, seleção vazia, layouts com lacunas e conversões de DPI em funções puras. Usar bitmap sintético com padrões conhecidos para verificar recorte. Testes de UI/Win32 não são substituídos por mocks.

Metas iniciais de desempenho (medir, não prometer): overlay visível em até 500 ms em 2 monitores Full HD em PC típico, medindo do recebimento da ação até a UI pronta; CPU em repouso próxima de 0%; evitar crescimento monotônico de memória e handles após ciclos de captura. Registrar mediana e p95, hardware e topologia. Otimizar somente após obter baseline. Monitor 4K/HDR não pode ser presumido equivalente.

O MVP é aceito quando T01–T17, T20–T22 forem aprovados nos cenários aplicáveis e disponíveis, com T18/T19 e demais cenários reportados separadamente. Qualquer falha em T03–T08 ou T15 impede afirmar que o problema original está resolvido. Testes não executados ficam explicitamente pendentes; não convertê-los em PASS.

## 13. Build, publicação e entrega

Pré-requisito de desenvolvimento: Windows com SDK .NET 10 e suporte WPF; Visual Studio ou CLI `dotnet`. Checar `dotnet --info` antes de instalar componentes. A execução final será Windows nativa. Um build fora do Windows, quando suportado com `EnableWindowsTargeting`, não comprova execução nem captura real.

Comandos de referência (ajustar nomes conforme solução criada):

```powershell
dotnet --info
dotnet restore RBShot.sln
dotnet build RBShot.sln -c Release
dotnet test RBShot.sln -c Release --no-build
dotnet publish src/RBShot.App/RBShot.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false -o artifacts/RBShot-win-x64
```

- Definir `AssemblyName` como `RBShot` e metadados do produto RBTech Soluções. Não ativar trimming no WPF sem compatibilidade comprovada.
- Validar a saída de publicação em uma máquina sem SDK .NET. Se o bundle exigir arquivos adicionais, entregar a pasta completa em ZIP; não afirmar que apenas o EXE basta antes de testar. Self-contained aumenta tamanho em disco, mas evita exigir runtime pré-instalado.
- README deve incluir como compilar, executar, sair, configurar atalhos, testar os dois monitores e remover a inicialização automática. Documentar a possibilidade de aviso SmartScreen em binário não assinado; não instruir a desativar proteções do Windows.
- Gerar SHA-256 do pacote final se publicado. Não distribuir automaticamente nem fazer push/commit remoto sem autorização. Instalador e assinatura digital ficam para fase posterior.

## 14. Referências técnicas oficiais

- [Microsoft — Multiple display monitors](https://learn.microsoft.com/en-us/windows/win32/gdi/about-multiple-display-monitors)
- [Microsoft — BitBlt](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/nf-wingdi-bitblt)
- [Microsoft — Capturing an image](https://learn.microsoft.com/en-us/windows/win32/gdi/capturing-an-image)
- [Microsoft — Per-monitor DPI-aware WPF](https://learn.microsoft.com/en-us/windows/win32/hidpi/declaring-managed-apps-dpi-aware)
- [Microsoft — High DPI desktop development](https://learn.microsoft.com/en-us/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows)
- [Microsoft — Application manifests](https://learn.microsoft.com/en-us/windows/win32/sbscs/application-manifests)
- [Microsoft — RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)
- [Microsoft — EnumDisplayMonitors](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumdisplaymonitors)
- [Microsoft — GetSystemMetrics](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getsystemmetrics)
- [Microsoft — Desktop Duplication API](https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/desktop-dup-api)

## 15. Primeira tarefa para o agente

Inicie pela Etapa A. Inspecione o ambiente/repositório, implemente a solução mínima com manifesto DPI, tray, diagnóstico, atalho global e captura real do desktop virtual. Implemente os testes de geometria desde o início. Compile, execute os testes que o ambiente permitir e documente os passos para reproduzir a falha e validar a captura em dois monitores. Se o ambiente não permitir execução gráfica Windows, entregue o código e os comandos, indicando claramente quais validações ficaram pendentes. Não avance para editor, OCR ou outras funcionalidades antes da homologação do núcleo.

**O sucesso do RBShot não é apenas gerar uma imagem: é eliminar a necessidade de escolher o monitor e garantir uma captura previsível em qualquer tela disponível.**
