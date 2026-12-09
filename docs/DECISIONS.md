# Decisões e premissas

## D001 — .NET Framework 4.8.1 em vez de .NET 10 (2026-12-08)

**Contexto:** a máquina de desenvolvimento não tem o SDK .NET instalado, mas tem o .NET Framework 4.8.1 (release 534296) e o compilador `csc.exe` em `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`.
**Decisão (aprovada pelo usuário):** usar C# no .NET Framework 4.8.1, compilado pelo `csc.exe` do sistema.
**Consequências:**
- Nada precisa ser instalado. O EXE tem cerca de 120 KB e roda em qualquer Windows 10/11 sem instalar runtime, o que substitui o self-contained da seção 13.
- O compilador só aceita C# 5. Não há NuGet, portanto não há xUnit (ver D004).
- O código migra para .NET 10 com poucas mudanças se o SDK for instalado no futuro.

## D002 — WinForms + GDI/GDI+ em vez de WPF

As janelas de sobreposição precisam de alinhamento exato em pixels físicos, por monitor, com escalas diferentes. No WinForms com processo PerMonitorV2 e `AutoScaleMode.None`, as coordenadas de janela e de mouse já são pixels físicos e não existe conversão para DIPs. Isso elimina a principal fonte de desalinhamento do WPF.
- Tamanhos de UI (botões, fontes, alças) são convertidos pelo DPI **do monitor** onde ficam (`DpiMath.DipToPhysical`).
- `WM_DPICHANGED` é ignorado nas sobreposições para que o Windows não as redimensione.

## D003 — Um único EXE, com camadas separadas por pasta

`src/Clipa.Core` (puro), `src/Clipa.Windows` (Win32) e `src/Clipa.App` (UI) são compilados juntos em `Clipa.exe`. A independência do núcleo é verificada no build: os testes compilam apenas `Clipa.Core` com `/noconfig`, sem referência a WinForms, System.Drawing ou Win32.

## D004 — Framework de testes próprio

O executável `Clipa.Core.Tests.exe` usa um runner por reflexão (atributo `[Test]`) e sai com código ≠ 0 em caso de falha. Cobre geometria, topologia, seleção, DPI, recorte em bitmap sintético e nomes de arquivo.

## D005 — Backend de captura

GDI `BitBlt` com `SRCCOPY | CAPTUREBLT`:
- **Padrão:** um BitBlt do desktop virtual inteiro. As lacunas sem monitor são pintadas de preto depois.
- **Alternativo:** um BitBlt por monitor sobre um DIB preto (menu Diagnóstico).

O alpha é forçado para opaco (GDI não produz alpha válido). Em cada captura são registradas estatísticas de pixels não pretos por monitor, para detectar capturas pretas suspeitas.

## D006 — Escopo antecipado: editor rápido (pedido do usuário em 2026-12-08)

O usuário pediu as funções do estilo Lightshot (selecionar, desenhar setas e formas, copiar, salvar) junto com as Etapas B e C. Foram implementadas na mesma entrega:
- **Ferramentas:** lápis, linha, seta, retângulo, elipse, marcador, texto, numeração e "ocultar" (retângulo sólido).
- **Cor e espessura:** paleta de 8 cores; a roda do mouse ajusta a espessura.
- **Edição:** desfazer e refazer.

Desfoque/pixelização ficaram de fora (não garantem anonimização). Para ocultar dados, a ferramenta é o retângulo sólido opaco.

## D007 — Comportamentos da sessão de seleção

- **Fechar:** Esc ou botão direito cancela. Alt+F4 também cancela a sessão inteira.
- **Copiar:** Enter, Ctrl+C ou duplo clique dentro da seleção copia e fecha.
- **Salvar:** Ctrl+S esconde as sobreposições e abre "Salvar como" (PNG padrão, JPEG opcional). Cancelar o diálogo **restaura a sessão**. A última pasta usada é lembrada enquanto o app estiver aberto.
- **Ferramenta ativa:** com uma ferramenta selecionada, só se desenha dentro da seleção; as alças continuam redimensionando. Sem ferramenta, arrastar dentro move a seleção e arrastar fora cria uma nova.
- **Monitores alterados:** se monitores, resolução ou DPI mudarem durante a seleção, a sessão é cancelada.
- **Clipboard:** recebe bitmap (CF_BITMAP/DIB) e PNG, com `copy=true` para os dados persistirem após o fechamento.

## D008 — Pendências conscientes

- **Configurações:** ainda não há arquivo de configurações JSON (atalho configurável, pasta padrão, inicialização com o Windows). Os padrões estão fixos no código: Print Screen + Ctrl+Shift+F9, e capturas em `Imagens\Clipa`.
- **Pacote:** não há publicação em ZIP/SHA-256. O EXE em `artifacts\bin\Release` é autocontido para .NET Framework 4.8.

## D009 — Logo: clipe de papel prata (2026-12-08)

Escolhido pelo usuário entre as opções do quadro de design. O desenho é um clipe alongado (proporção ~1:3) com três voltas encaixadas. Fica sem fundo, em prata com reflexo e contorno preto fino, inclinado 40° para a direita.
- O desenho é feito em código (`src/Clipa.App/Views/AppIcon.cs`).
- Em 32 px ou menos o traço e o contorno engrossam, para o clipe não sumir na bandeja.
- `Clipa.exe --export-icon assets` gera `assets/clipa.ico` (16–256 px) e PNGs de prévia.
- O `build.ps1` embute `assets/clipa.ico` no executável (`/win32icon`).
- O nome do produto foi definido depois, na D011.

## D010 — Exportação silenciosa (pedido do usuário, 2026-12-08)

Copiar e salvar não mostram notificação em caso de sucesso. A sessão fecha e pronto. A bandeja só avisa em três casos:
- falha de captura, cópia ou gravação;
- atalho que não pôde ser registrado ao iniciar;
- as capturas de diagnóstico do menu.

## D011 — Nome do produto: Clipa (2026-12-08)

O usuário escolheu **Clipa** para combinar com o logo de clipe ("clipa a tela"). O nome provisório era RBShot. A marca da empresa continua RBTech Soluções.
- **Executável:** `Clipa.exe`. Testes: `Clipa.Core.Tests.exe`.
- **Código:** namespaces `Clipa.*` e pastas `src/Clipa.*`.
- **Pastas do usuário:** dados e logs em `%LOCALAPPDATA%\RBTech\Clipa`, capturas em `Imagens\Clipa`. A pasta antiga `%LOCALAPPDATA%\RBTech\RBShot` só tem logs e pode ser apagada à mão.
- **Arquivos gerados:** capturas `Clipa_yyyy-MM-dd_HH-mm-ss-fff.png`, ícone `assets/clipa.ico`.
- **Não renomeado:** a pasta raiz do repositório continua `RBShot`, porque renomeá-la quebraria a sessão de trabalho atual e atalhos do usuário. O `AGENTS.md` original mantém o texto da especificação (que fala em RBShot) e vale para o Clipa.
- **Pendente:** antes de distribuir, pesquisar a disponibilidade do nome (INPI, Microsoft Store).

## D012 — Gravação de tela antecipada (2026-12-08)

O usuário pediu gravação de região com Shift+Print Screen. O AGENTS.md deixava isso para a v1.4 "mediante aprovação de escopo"; o pedido explícito do usuário é essa aprovação.
- **Seleção ao vivo:** a tela NÃO é congelada. Uma janela em camadas translúcida por monitor escurece o desktop; a área arrastada fica transparente. Arrasto atravessa monitores (pixels físicos globais).
- **Captura:** GDI `BitBlt` a cada quadro (30 fps padrão, 60 opcional) + cursor desenhado com `DrawIconEx`. Dimensões arredondadas para pares (H.264).
- **Codificação:** Media Foundation do Windows (sem dependências externas): MP4 com H.264 High, hardware quando disponível, com recuo para software.
  - Padrão "Alta": VBR com média de ~0,3 bit/pixel/quadro (4 a 40 Mbps; 1080p30 ≈ 18,7 Mbps de teto médio). Telas paradas gastam bem menos.
  - Opção "Arquivo menor": VBR por qualidade 90.
  - Medição (`--encode-test`, quadros sintéticos 1080p30 com texto rolando e vídeo, PSNR de luminância): versão inicial (qualidade 72) 40,2 dB a 7,5 Mbps; "Arquivo menor" 42,9 dB a 11,4 Mbps; "Alta" 48,3 dB a 15,5 Mbps, visualmente sem perdas.
  - Limite do formato: H.264 4:2:0 guarda a cor em meia resolução. Texto colorido pequeno pode ficar com bordas levemente borradas em qualquer taxa; a nitidez do texto (luminância) é preservada.
- **Áudio:** WASAPI compartilhado, 48 kHz estéreo, mixado em AAC 192 kbps. **Saída do sistema (loopback) ligada por padrão; microfone (entrada) desligado por padrão**, ativável em Configurações. O mixer segue o relógio da gravação e completa com silêncio, mantendo áudio e vídeo sincronizados. Falha de uma fonte vira aviso; o vídeo continua.
- **Durante a gravação:** moldura vermelha fora da área e barra flutuante (tempo, Parar, Descartar), ambas excluídas da captura com `WDA_EXCLUDEFROMCAPTURE`. Shift+Print Screen de novo, a barra ou o clique na bandeja param e salvam.
- **Arquivo:** `Vídeos\Clipa\Clipa_yyyy-MM-dd_HH-mm-ss-fff.mp4`. Salvar é silencioso (D010); só falhas notificam.
- **Configurações:** primeiro uso do `settings.json` (`%LOCALAPPDATA%\RBTech\Clipa`), versionado, escrita atômica, arquivo inválido preservado como `.bad`.
- **Limites conhecidos:** conteúdo com DRM aparece preto; jogos em tela cheia exclusiva podem não ser capturados por GDI; Windows "N" precisa do Media Feature Pack.

## D013 — Instalador, início com o Windows e código aberto (2026-12-08)

O usuário aprovou a versão e pediu instalador com início silencioso com o Windows e publicação do código.
- **Instalador próprio** (`src/Clipa.Setup`, gerado por `scripts/publish.ps1`): um .exe com o `Clipa.exe` embutido, compilado pelo mesmo `csc.exe`. Evita depender de Inno Setup/WiX, que não estão instalados.
- **Por usuário, sem administrador:** instala em `%LOCALAPPDATA%\Programs\Clipa`; registra em `HKCU` o "Aplicativos instalados" e, se marcado (padrão), `HKCU\...\Run\Clipa = "Clipa.exe" --startup`.
- **Início silencioso:** `--startup` abre só o ícone na bandeja; se já houver uma instância, sai sem mensagem.
- **Atualização e desinstalação:** o instalador fecha o Clipa em execução pelo evento nomeado `Local\RBTech.Clipa.Exit`. A desinstalação remove programa, atalho, registro, configurações e logs; mantém `Imagens\Clipa` e `Vídeos\Clipa`.
- **Configurações:** nova opção "Iniciar com o Windows", que liga/desliga a mesma entrada `Run`.
- **Sobre:** janela própria com link para https://github.com/rubemalecks/clipa e para a última versão (o navegador só abre ao clicar; o Clipa continua sem acesso à rede).
- **Código aberto:** licença MIT, repositório público `rubemalecks/clipa`; instalador, zip portátil e SHA256SUMS anexados à versão no GitHub. O link `releases/latest/download/Clipa-Setup.exe` sempre aponta para a última versão.
- **Não assinado:** sem certificado de assinatura de código; o SmartScreen pode avisar. Documentado no README.
- **Versão:** 0.3.0 (primeira pública).

## D014 — Copiar texto da imagem (OCR) (2026-12-08)

- **Motor:** `Windows.Media.Ocr` (OCR do próprio Windows 10/11), offline, nos idiomas de OCR instalados; usa os idiomas do perfil do usuário e, na falta, o primeiro disponível.
- **Compilação:** referências aos `.winmd` de `System32\WinMetadata` e às pontes `System.Runtime.dll`/`System.Runtime.WindowsRuntime.dll` do .NET Framework, sem SDK. Como o Windows não traz o `Windows.winmd` unificado, não se usa `AsBuffer`/`AsTask`: buffer via `CryptographicBuffer` e espera pelo evento `Completed`.
- **Pré-processamento:** recorte original sem anotações, ampliado 2x (bicúbico), tons de cinza, invertido se o fundo for escuro.
- **Pós-processamento:** trechos na mesma altura viram uma linha, com TAB entre colunas distantes (cola em planilhas); correção de dígitos confundidos só em palavras quase numéricas ("le2,7e" → "102,70") e "RS" → "R$" antes de números.
- **Interface:** botão "Copiar texto" e Ctrl+T na barra de ações. O texto é copiado e aparece numa janela editável (copiar tudo/seleção).
- **Limites:** letra de mão, texto muito pequeno/borrado e fontes com zero cortado (ex.: Consolas) podem sair com erros.

## D015 — Instalador assume a tecla Print Screen (opcional) (2026-12-08)

Pedido do usuário: no instalador, opção para o Print Screen abrir o Clipa "substituindo o programa atual". É uma alteração de configuração do Windows autorizada pelo usuário, feita só quando a opção está marcada.
- Grava `HKCU\Control Panel\Keyboard\PrintScreenKeyForSnippingEnabled = 0` (sem administrador) e guarda o valor anterior.
- Capturadores conhecidos (Lightshot, Greenshot, ShareX, Flameshot, PicPick, Snagit, Monosnap, Screenpresso, Gadwin) abertos são fechados; suas entradas em `HKCU\...\Run` e atalhos da pasta Inicializar são guardados e removidos. **Nada é desinstalado.**
- O estado fica em `HKCU\Software\RBTech\Clipa\Setup` e os atalhos em `startup-backup` na pasta do Clipa; a desinstalação restaura tudo.
- Não toca em OneDrive/Dropbox (podem usar Print Screen se o usuário ligou isso neles) nem em entradas de `HKLM` (exigiriam administrador).
- A mudança do atalho do Windows pode exigir sair e entrar de novo na sessão.
- **Versão:** 0.4.0.

## D016 — Atualização pelo próprio programa, OCR com dicionário (2026-12-08)

Pedido do usuário: "instalar atualização pelo próprio programa" e "melhorar o leitor OCR".
- **Atualização:** bandeja → "Procurar atualizações..." e link no Sobre. Só acessa a rede quando o usuário clica (não há verificação automática nem envio de dados além da requisição). Consulta `api.github.com/repos/rubemalecks/clipa/releases/latest`, baixa `Clipa-Setup.exe` e `SHA256SUMS.txt` da mesma versão, confere o hash e executa o instalador com `/silent` (na mesma pasta, se instalado; mantém `/noautostart` se a inicialização estiver desligada). O instalador fecha o Clipa pelo evento de saída e abre a versão nova. O arquivo fica em `%LOCALAPPDATA%\RBTech\Clipa\updates` e é apagado na próxima atualização. Limite: o hash protege contra download corrompido, não contra o repositório comprometido (binário não assinado).
- **OCR:** lê em até 3 escalas (2x, 3x, 1,5x) e fica com a leitura com mais palavras do dicionário; depois corrige palavras inexistentes quando UMA troca típica de OCR (o/c, rn/m, cl/d, l/I, acentos...) gera uma palavra válida. Dicionários: corretor ortográfico do Windows (ISpellChecker, idiomas instalados) + lista de palavras em inglês ENABLE (domínio público) embutida (~440 KB comprimida), pois telas têm muitos termos em inglês e o Windows costuma ter só o dicionário do idioma do sistema. Exemplo do usuário: "lioense" → "license".
- **Qualidade dos prints:** pedido "os prints devem seguir a mesma qualidade da imagem original". Medido com `--selftest-quality`: recorte, PNG salvo e área de transferência são idênticos pixel a pixel à captura (0 pixels diferentes). Ajuste: a área de transferência deixou de publicar o bitmap do GDI+ (CF_BITMAP com alfa indefinido, que alguns programas liam como transparente, deixando a imagem colada lavada ou escura) e passou a publicar PNG + CF_DIB 32 bits com alfa 255; o Windows gera CF_BITMAP/CF_DIBV5 a partir dele. JPEG (opcional) passou de qualidade 92 para 100. Perda que acontece depois de colar (WhatsApp, redes sociais recomprimem a imagem) não depende do Clipa.
- **Versão:** 0.5.0.

