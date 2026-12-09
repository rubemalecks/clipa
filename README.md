# Clipa

<img src="assets/clipa-256.png" width="96" alt="Logo do Clipa: clipe de papel prata">

Captura e gravação de tela leve e offline para Windows, da RBTech Soluções.

- **Print Screen:** selecione uma área em **qualquer monitor**, inclusive atravessando dois, desenhe (setas, retângulos, texto, numeração, marcador, ocultar) e copie ou salve.
- **Shift+Print Screen:** grave uma área da tela em MP4 com o som do computador (e do microfone, se quiser).
- Não pede para escolher a tela. Sem conta, sem rede, sem telemetria. Código aberto (licença MIT).

## Baixar e instalar

**[⬇ Baixar o instalador (Clipa-Setup.exe)](https://github.com/rubemalecks/clipa/releases/latest/download/Clipa-Setup.exe)**

1. Abra o `Clipa-Setup.exe` e clique em **Instalar**. Não pede administrador: instala só para o seu usuário, em `%LOCALAPPDATA%\Programs\Clipa`.
2. Pronto. O Clipa abre na bandeja e, com a opção marcada (padrão), **inicia junto com o Windows em silêncio**, só o ícone perto do relógio.

O instalador não é assinado digitalmente; o Windows SmartScreen pode mostrar "O Windows protegeu o computador". Clique em **Mais informações → Executar assim mesmo**. A soma SHA-256 de cada arquivo está em `SHA256SUMS.txt`, na [página de versões](https://github.com/rubemalecks/clipa/releases/latest).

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

- Saia de outros capturadores (Lightshot, Flameshot, ShareX). O Clipa avisa ao iniciar se a tecla estiver ocupada.
- Em Configurações → Acessibilidade → Teclado, desative "Usar a tecla Print Screen para abrir a captura de tela".
- Bandeja → Diagnóstico mostra monitores, DPI, estado dos atalhos e outros capturadores em execução.

## Compilar a partir do código

Basta o Windows com .NET Framework 4.8. Não é preciso SDK nem Visual Studio: o script usa o compilador C# que vem com o Windows.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1     # compila e roda os testes -> artifacts\bin\Release\Clipa.exe
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1   # gera instalador, zip portátil e SHA256SUMS.txt em artifacts\publish
```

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
