@AGENTS.md

## Notas específicas deste repositório

- Stack efetiva: **C# 5 / .NET Framework 4.8.1 + WinForms**, compilado com o `csc.exe` do Windows (sem SDK .NET). Ver `docs/DECISIONS.md` (D001–D003), que prevalece sobre a tabela da seção 3 do AGENTS.md.
- Build e testes: `powershell -ExecutionPolicy Bypass -File scripts\build.ps1`.
- Código C# deve compilar em C# 5: sem `$"..."`, `?.`, `nameof`, membros `=>`, inicializadores de auto-propriedade ou `{ get; }` somente leitura.
- Estado atual e próximo passo: `docs/STATUS.md`.
