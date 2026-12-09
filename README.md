# Clipa

<img src="assets/clipa-256.png" width="96" alt="Logo do Clipa: clipe de papel prata">

**Captura, anotação e gravação de tela para Windows.** Leve, offline e de código aberto, da RBTech Soluções.

- **Print Screen:** selecione uma área de **qualquer monitor**, inclusive atravessando dois, desenhe, **numere os passos** e copie ou salve. Ou **copie o texto da imagem** (OCR).
- **Shift+Print Screen:** **grave** uma área da tela em MP4, com o som do computador e, se quiser, do microfone.

**[⬇ Baixar o instalador](https://github.com/rubemalecks/clipa/releases/latest/download/Clipa-Setup.exe)** · Windows 10/11 · grátis

![Seleção atravessando dois monitores, com marcador, retângulo, seta, texto, numeração 1-2-3 e um dado oculto](docs/images/captura-dois-monitores.png)

*Uma captura que atravessa os dois monitores: marcador amarelo, retângulo, seta, texto, numeração dos passos (1, 2, 3) e o e-mail do cliente oculto. A barra de ferramentas fica ao lado da seleção.*

## Diferenciais

| | |
|---|---|
| 🖥️ **Dois ou mais monitores, sem perguntar** | Print Screen congela todas as telas ao mesmo tempo. Selecione em qualquer uma, ou atravessando duas, sem escolher monitor. Funciona com monitores à esquerda/acima do principal e trabalha em pixels físicos de cada monitor, pensado para escalas diferentes (125%, 150%). |
| 🔢 **Numeração de passos** | Clique e o Clipa coloca 1, 2, 3... em sequência. Ideal para tutoriais, chamados de suporte e manuais. |
| ✏️ **Editor rápido na própria seleção** | Lápis, linha, seta, retângulo, elipse, marcador, texto, cores e espessura (roda do mouse), com desfazer/refazer. |
| 🔤 **Copia o texto da imagem** | Selecione uma área com texto e clique em "Copiar texto" (Ctrl+T): o Clipa lê o texto com o OCR do próprio Windows, offline, confere as palavras no dicionário (português e inglês) e corrige trocas típicas de letra, e copia. Tabelas viram colunas separadas por TAB, prontas para colar no Excel. |
| ⌨️ **Assume a tecla Print Screen** | Na instalação, uma opção faz o Print Screen abrir o Clipa no lugar da Ferramenta de Captura do Windows ou de outro capturador (Lightshot, Greenshot, ShareX...). Ao desinstalar, tudo volta como estava. |
| 🕶️ **Ocultar de verdade** | O retângulo de ocultar é sólido, não desfoque: o dado escondido não pode ser recuperado da imagem. |
| 🎬 **Grava a tela também** | Shift+Print Screen grava uma área sem congelar a tela. MP4 (H.264 + AAC) que abre em qualquer player e vai direto para o WhatsApp ou YouTube. |
| 🔊 **Som do computador e microfone** | O áudio do computador já vem ligado; o microfone é uma opção nas Configurações. Os dois são mixados e sincronizados com o vídeo. |
| 👻 **A moldura não aparece no vídeo** | A moldura vermelha e a barra de controle ficam visíveis para você, mas o Windows as exclui da gravação. |
| 🤫 **Silencioso** | Copiar e salvar não abrem janelas nem notificações. Inicia com o Windows só como um ícone na bandeja. |
| 🪶 **Leve** | Cerca de 300 KB. Não instala runtime: usa o .NET Framework e os codificadores que já vêm no Windows. Não pede administrador. |
| 🔒 **Privado** | Sem conta e sem telemetria. Nada é enviado para lugar nenhum; a internet só é usada quando você mesmo clica em "Procurar atualizações". Código aberto (MIT). |
| 🔄 **Atualiza sozinho, quando você pede** | Bandeja → Procurar atualizações: baixa a versão nova do GitHub, confere o SHA-256 e instala sem perguntas, mantendo suas configurações. |

## O que ele faz

### Capturar e anotar (Print Screen)

![Imagem copiada: recorte com marcador, retângulo, seta, texto, numeração e dado oculto](docs/images/resultado-anotado.png)

*O que vai para a área de transferência (Enter / Ctrl+C) ou para o arquivo PNG/JPEG (Ctrl+S): só o recorte, com as anotações, sem escurecimento nem barras.*

### Copiar o texto da imagem (Ctrl+T)

![Janela com o texto lido de uma tabela, com colunas separadas](docs/images/texto-extraido.png)

*Selecione a área e clique no botão de texto (ou Ctrl+T). O texto vai direto para a área de transferência e aparece numa janela para corrigir, selecionar um trecho ou copiar de novo. A leitura usa o OCR do Windows, nos idiomas instalados no sistema, sem internet. As anotações desenhadas são ignoradas.*

### Gravar a tela (Shift+Print Screen)

![Gravação em andamento: moldura vermelha em volta da área e barra com tempo, parar e descartar](docs/images/gravacao.png)

*Durante a gravação a tela continua normal. A moldura vermelha marca a área e a barra mostra o tempo, com ■ para parar e salvar e ✕ para descartar. Nenhuma das duas aparece no vídeo.*

### Janelas de configurações e sobre

<img src="docs/images/configuracoes.png" width="430" alt="Janela de configurações do Clipa"> <img src="docs/images/sobre.png" width="430" alt="Janela Sobre do Clipa">

## Baixar e instalar

**[⬇ Baixar o instalador (Clipa-Setup.exe)](https://github.com/rubemalecks/clipa/releases/latest/download/Clipa-Setup.exe)**

1. Abra o `Clipa-Setup.exe` e clique em **Instalar**. Não pede administrador: instala só para o seu usuário, em `%LOCALAPPDATA%\Programs\Clipa`.
2. Opções do instalador (todas marcadas por padrão):
   - **Iniciar com o Windows**, em silêncio, só o ícone perto do relógio;
   - **Usar a tecla Print Screen para o Clipa**: desliga o atalho da Ferramenta de Captura do Windows e fecha outros capturadores que usam a tecla (Lightshot, Greenshot, ShareX, Flameshot, PicPick, Snagit, Monosnap, Screenpresso), tirando-os da inicialização. Eles **não são desinstalados**, e a desinstalação do Clipa restaura tudo;
   - **Criar atalho na área de trabalho**, com o ícone do Clipa (o menu Iniciar sempre ganha um atalho);
   - **Abrir o Clipa ao concluir**.

O instalador não é assinado digitalmente; o Windows SmartScreen pode mostrar "O Windows protegeu o computador". Clique em **Mais informações → Executar assim mesmo**. A soma SHA-256 de cada arquivo está em `SHA256SUMS.txt`, na [página de versões](https://github.com/rubemalecks/clipa/releases/latest).

### Atualizar

Bandeja → **Procurar atualizações...** (ou o link na janela Sobre). Se houver versão nova, clique em **Baixar e instalar**: o Clipa baixa o instalador do GitHub, confere o SHA-256 publicado junto e, se bater, instala em silêncio na mesma pasta e abre de novo. Configurações, inicialização com o Windows e a opção do Print Screen são mantidas. O Clipa não procura atualizações sozinho.

Prefere sem instalar? Baixe o [Clipa-portable.zip](https://github.com/rubemalecks/clipa/releases/latest/download/Clipa-portable.zip) e execute o `Clipa.exe`.

**Requisitos:** Windows 10 ou 11 (64 bits) com .NET Framework 4.8, que já vem no Windows. Em edições "N" do Windows, a gravação precisa do Media Feature Pack.

**Desinstalar:** Configurações do Windows → Aplicativos → Aplicativos instalados → Clipa → Desinstalar. Suas capturas (`Imagens\Clipa`) e vídeos (`Vídeos\Clipa`) são mantidos.

**Desligar o início com o Windows:** bandeja → Configurações → desmarque "Iniciar com o Windows".

## Usar

1. Depois de instalado, o Clipa fica na bandeja, perto do relógio (ícone do clipe). Ele inicia sozinho com o Windows, sem abrir janelas.
2. Abra a seleção por um destes caminhos:
   - **Print Screen**;
   - **Ctrl+Shift+F9**, se o Print Screen estiver ocupado por outro programa;
   - clique esquerdo no ícone da bandeja.
3. Arraste para selecionar. Depois é possível ajustar pelas alças, mover arrastando ou mover com as setas do teclado (Shift = 10 px).
4. Ferramentas (coluna ao lado da seleção): lápis, linha, seta, retângulo, elipse, marcador, texto, numeração, ocultar e cor. A roda do mouse muda a espessura.

| Tecla | Ação |
|---|---|
| Enter / Ctrl+C / duplo clique | Copiar para a área de transferência e fechar |
| Ctrl+S | Salvar como PNG ou JPEG |
| Ctrl+T | Copiar o texto da imagem (OCR) |
| Ctrl+Z / Ctrl+Y | Desfazer / refazer |
| Esc / botão direito | Cancelar (no texto, Esc conclui a digitação) |

### Gravar a tela

1. **Shift+Print Screen** (ou bandeja → Gravar região da tela). A tela continua ao vivo, só escurecida.
2. Arraste para escolher a área (pode atravessar monitores). Esc ou botão direito cancela.
3. A gravação começa: moldura vermelha em volta da área e uma barra com o tempo. Nenhuma das duas aparece no vídeo.
4. Para terminar: **Shift+Print Screen** de novo, o botão ■ da barra ou um clique no ícone da bandeja. O ✕ descarta.

O vídeo é salvo em `Vídeos\Clipa` como MP4 (H.264 + AAC), que abre em qualquer player e pode ser enviado no WhatsApp, YouTube etc.

### Configurações

Clique direito no ícone da bandeja → **Configurações...**:

| Opção | Padrão | Observação |
|---|---|---|
| Iniciar com o Windows | Ligado (pelo instalador) | Só o ícone na bandeja, sem abrir janelas |
| Gravar o áudio do computador (saída) | Ligado | O que toca nas caixas de som ou fones |
| Gravar o microfone (entrada) | Desligado | Ligue para narrar; mixado com o som do computador |
| Mostrar o cursor do mouse no vídeo | Ligado | |
| Quadros por segundo | 30 | 60 deixa movimentos mais fluidos e o arquivo maior |
| Qualidade do vídeo | Alta | "Arquivo menor" economiza espaço com um pouco menos de nitidez em movimento |

Tamanho aproximado na qualidade Alta, 1080p a 30 fps: 30 a 120 MB por minuto quando há muito movimento; bem menos com a tela parada.

**Sair:** clique direito no ícone da bandeja → Sair.

**Sobre:** clique direito → Sobre mostra a versão e o link deste repositório.

## Problemas com o Print Screen

- O jeito mais fácil: rode o instalador de novo com **Usar a tecla Print Screen para o Clipa** marcado.
- Se a Ferramenta de Captura ainda abrir, saia e entre de novo no Windows, ou desative em Configurações → Acessibilidade → Teclado → "Usar a tecla Print Screen para abrir a captura de tela".
- Se outro programa ainda pegar a tecla, saia dele (o Clipa avisa ao iniciar se a tecla estiver ocupada). O OneDrive e o Dropbox também podem usar o Print Screen quando a opção de salvar capturas está ligada neles.
- O Ctrl+Shift+F9 e o clique no ícone da bandeja sempre abrem a captura.
- Bandeja → Diagnóstico mostra monitores, DPI, estado dos atalhos e outros capturadores em execução.

## Compilar a partir do código

Basta o Windows com .NET Framework 4.8. Não é preciso SDK nem Visual Studio: o script usa o compilador C# que vem com o Windows.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1     # compila e roda os testes -> artifacts\bin\Release\Clipa.exe
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1   # gera instalador, zip portátil e SHA256SUMS.txt em artifacts\publish
artifacts\bin\Release\Clipa.exe --render-docs docs\images      # regera as imagens deste README
```

As imagens do README são desenhadas pelo próprio Clipa a partir de um desktop fictício (`src/Clipa.App/DocsRenderer.cs`), com o mesmo código das sobreposições e da barra de gravação. Nenhuma tela real é usada.

Estrutura:

| Pasta | Conteúdo |
|---|---|
| `src/Clipa.Core` | Geometria, seleção, nomes de arquivo, log (sem Win32 nem interface) |
| `src/Clipa.Windows` | Win32: monitores, atalhos, captura GDI, gravação (Media Foundation + WASAPI) |
| `src/Clipa.App` | Bandeja, sobreposições de seleção, editor, gravação, configurações |
| `src/Clipa.Setup` | Instalador por usuário |
| `tests/Clipa.Core.Tests` | Testes do núcleo |

## Documentação

- `docs/ARCHITECTURE.md`: arquitetura
- `docs/DECISIONS.md`: decisões técnicas
- `docs/TESTING.md`: roteiro de testes
- `docs/STATUS.md`: estado atual

## Licença

[MIT](LICENSE) © RBTech Soluções.

A lista de palavras em inglês usada para corrigir o OCR (`src/Clipa.Windows/Ocr/Data/en-words.txt.gz`) vem da ENABLE word list, de domínio público.
