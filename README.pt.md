[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE Disk Monitor

Um pequeno utilitário para Windows: veja em tempo real a E/S de disco dos **processos relacionados ao ACE (AntiCheatExpert)** e seja avisado quando ocorrer uma **escrita anormal**.

Ele apenas usa os contadores de E/S de processos do sistema para exibição — não injeta código, não instala hooks, não lê nem grava a memória de outros processos, não carrega nem modifica drivers e também não precisa de privilégios de administrador.

> ⚠️ **Isenção de responsabilidade**
> Este projeto apenas lê os contadores de E/S dos processos locais por meio das APIs do sistema, **não interage com jogos, componentes anti-cheat nem qualquer software de segurança**, e não tem qualquer relação com a Tencent / o ACE oficial.
> Nos termos de serviço de alguns jogos, o uso de qualquer ferramenta de terceiros pode ser controverso; avalie por conta própria e assuma o risco do uso.
> Este projeto é fornecido sob a licença MIT «como está» (AS IS), sem qualquer garantia expressa ou implícita.

---

## Recursos

- **Descoberta automática de processos ACE**: o nome do processo corresponde a `^(SGuard|ACE-|AntiCheatExpert)`, ou o caminho do executável contém `\AntiCheatExpert\`.
- **Amostragem uma vez por segundo**, a interface exibe em tempo real 4 métricas:
  - Velocidade de leitura (MB/s)
  - Velocidade de escrita (MB/s)
  - IOPS de leitura (operações/segundo)
  - Operações de metadados (operações/segundo, aproximadas com `OtherOperationCount`)
- **Alerta apenas para escrita** (três tipos, banner vermelho + som de aviso + log):
  - **Escrita sustentada**: a escrita total de todos os processos ACE é ≥ 10 MB/s e se mantém por ≥ 3 segundos
  - **Escrita repentina**: um único processo ACE escreve a ≥ 60 MB/s
  - **Escrita acumulada**: a escrita acumulada de uma única sessão é ≥ 50 GB (avisa apenas uma vez por sessão)
  - Velocidade de leitura, IOPS de leitura e operações de metadados **são apenas exibidos, sem alerta**: a vida útil do SSD é determinada principalmente pela escrita, a leitura quase não causa desgaste, e leituras intensas geralmente são carregamento do jogo ou verificação de arquivos.
- **Linha de base adaptativa**: nos 60 segundos após o início de cada sessão, coleta amostras tranquilas (leitura e escrita < 3 MB/s); se o número de amostras for ≥ 20, o limite efetivo é elevado para `max(limite padrão, média + 2.5×desvio padrão)`, evitando falsos alarmes causados pelo ruído de E/S da própria máquina; se as amostras forem insuficientes ou o desvio padrão for 0, volta ao limite padrão.
- **Amostragem de baixo custo**: prefere uma única consulta ao kernel com `NtQuerySystemInformation(SystemProcessInformation)` (cerca de 3 ms) para obter os contadores de E/S de todos os processos do sistema; na inicialização, faz uma autoverificação do layout da estrutura comparando com `GetProcessIoCounters` do próprio processo, e em caso de falha recorre automaticamente ao WMI `Win32_Process` (cerca de 50 ms). A linha «Fonte de dados» da interface mostra o caminho realmente em uso.
- **Interface**: barra de status superior (ponto de status / texto de status / fonte de dados / caixa de seleção de inicialização automática / hora), 4 cartões de métricas, gráfico de tendência de leitura/escrita dos últimos 180 segundos, informações da sessão (número de processos, duração da sessão, leitura acumulada, escrita acumulada, pico de leitura, pico de escrita, número de alertas), descrição do limite atual e detalhes dos processos ACE.
- **Residente na bandeja do sistema**: clicar no botão de fechar da janela apenas a oculta na bandeja; clique duplo no ícone da bandeja para restaurar; menu de contexto da bandeja «Mostrar janela principal / Sair do monitoramento».
- **Instância única**: executar novamente ativa a janela existente, não abre uma segunda.
- **Inicialização automática**: marcar a caixa grava em `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (nome do valor `ACE硬盘监控`, valor: caminho completo do exe entre aspas), sem precisar de privilégios de administrador.
- **Logs**: `%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log` (acrescentado por dia, mantido por 30 dias; alertas, início/fim de sessão, atualizações do limite adaptativo e exceções são registrados).
- **Tratamento global de exceções**: exceções não tratadas tanto da thread da interface quanto de outras threads são gravadas no log, sem exibir caixa de erro.
- **Redimensionamento da janela**: a posição dos controles e o tamanho da fonte são escalados proporcionalmente (mínimo 720×520).
- **Zero dependências**: depende apenas do .NET Framework 4.x incluído no Windows, compila em um único arquivo, não precisa instalar .NET SDK / Visual Studio / PowerShell.

## Interface

<!-- Após executar, salve uma captura de tela como docs/screenshot.png e descomente a linha seguinte -->
<!-- ![screenshot](docs/screenshot.png) -->

| Área | Conteúdo |
|---|---|
| Barra de status superior | Indicador de status, texto de status (Aguardando processos ACE… / Monitorando · processos ACE n / ⚠ Atividade de disco anormal detectada), fonte de dados, caixa de seleção de inicialização automática, hora atual |
| Cartões de métricas | Velocidade de leitura, velocidade de escrita, IOPS de leitura, operações de metadados |
| Gráfico de tendência | Últimos 180 pontos de amostragem (cerca de 180 segundos), ciano = leitura, amarelo = escrita |
| Informações da sessão | Número de processos, duração da sessão, leitura acumulada, escrita acumulada, pico de leitura, pico de escrita, número de alertas |
| Limite atual | Exibe em tempo real o limite de alerta de escrita em vigor (atualiza após a adaptação) |
| Detalhes dos processos ACE | PID de cada processo ACE, MB/s de leitura/escrita, operações de metadados/segundo |
| Banner de alerta | Quando a condição é acionada, aparece no topo da janela com fundo vermelho e texto branco, acompanhado do som de aviso do sistema (enquanto durar, repete a cada 12 segundos) |

## Requisitos

- Windows 10 / 11 x64 (usa o .NET Framework 4.x incluído no sistema)
- Não precisa de privilégios de administrador
- O ramo de 32 bits apenas mantém os deslocamentos da estrutura e **não foi verificado**; recomenda-se usar apenas x64

## Início rápido

### Opção A: executar diretamente o programa compilado

1. Clique duas vezes em `build-exe.cmd` para gerar `ACE-Disk-Monitor.exe` (ou baixe o exe da Release);
2. Clique duas vezes em `ACE-Disk-Monitor.exe`;
3. Inicie o jogo ou aguarde os processos ACE aparecerem; a interface entrará automaticamente em «Monitorando · processos ACE n»;
4. Fechar a janela = minimizar para a bandeja; para sair de vez, clique com o botão direito no ícone da bandeja → «Sair do monitoramento».

### Opção B: compilar manualmente pela linha de comando

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

(`csc.exe` é o compilador C# do .NET Framework 4.x incluído no Windows, localizado em `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`.)

### Regenerar o ícone (opcional)

```bat
python make-icon.py
```

Implementado apenas com a biblioteca padrão do Python, gera `ace-monitor.ico` em vários tamanhos (16/32/48/64/128/256), sem precisar do PIL.

## Regras de alerta e limites

Os limites padrão estão escritos nos campos de `MainForm` em `ace-monitor.cs`; três deles podem ser sobrescritos no registro em `HKCU\Software\AceDiskMonitor` (texto ou número, reinicie para aplicar): `WriteSustainMBps` (escrita sustentada, MB/s), `WriteSpikeMBps` (escrita repentina, MB/s), `CumulativeGB` (escrita acumulada, GB). O menu de contexto da bandeja oferece «Silenciar por 1 hora / Reativar som»; o estado de silêncio também é guardado no registro.

| Campo | Valor padrão | Descrição |
|---|---:|---|
| `Interval` | 1.0 | Intervalo de amostragem (segundos) |
| `WriteMBps` | 10.0 | Limite de escrita sustentada (MB/s, total de todos os processos ACE) |
| `WriteSustain` | 3 | Segundos consecutivos que a escrita sustentada precisa se manter |
| `SpikeMBps` | 60.0 | Limite de escrita repentina (um único processo, MB/s) |
| `TotalGB` | 50.0 | Limite de alerta de escrita acumulada por sessão (GB) |
| `Adaptive` | true | Se a linha de base adaptativa está ativada |
| `BaselineSec` | 60 | Segundos após o início da sessão para coletar amostras tranquilas |
| Coeficiente em `UpdateAdaptive` | 2.5σ | Limite efetivo = `max(limite padrão, média + 2.5×desvio padrão)`, no mínimo 20 amostras |

> Nota: após a adaptação, o limite de escrita repentina é `max(valor padrão de pico, 6 × limite efetivo de escrita sustentada)` (padrão 10 MB/s → 60 MB/s); apenas «escrita sustentada / escrita repentina / escrita acumulada» realmente acionam um alerta, enquanto leitura/varredura/metadados são apenas exibidos.

## Estrutura de diretórios

```
ace-monitor.cs        Código-fonte do programa principal (C# WinForms, arquivo único, v2: alerta apenas para escrita)
build-exe.cmd         Script de compilação em um clique (chama o csc.exe do .NET Framework 4.x incluído no sistema, gera ACE-Disk-Monitor.exe)
ace-monitor.ico       Ícone do programa
make-icon.py          Gera o ícone apenas com a biblioteca padrão (Python 3)
legacy/               Versão antiga em PowerShell (v1, inclui alertas de leitura/varredura, mantida como referência)
  ace-monitor-ui.ps1      Versão com interface gráfica PowerShell + WinForms
  ace-monitor-ui.cmd      Inicia a versão GUI (com janela de console)
  ace-disk-monitor.ps1    Versão de console PowerShell (parâmetros mais completos: autoverificação / temporização / logs / monitoramento do System)
  ace-disk-monitor.cmd    Script de inicialização (na verdade chama ace-monitor-ui.ps1)
```

## Versão Legacy em PowerShell (legacy/)

A v1 é uma implementação pura em PowerShell 5.1, não precisa compilar e pode ser alterada assim que aberta:

- A amostragem usa WMI `Win32_Process` (cerca de 50 ms por rodada), sem o caminho rápido de consulta ao kernel.
- **Os alertas incluem os de leitura**: leitura sustentada (≥15 MB/s × 3), leitura repentina (um único processo ≥60 MB/s), IOPS de leitura (≥1000 × 3), varredura (leitura sustentada + metadados ≥2000 operações/segundo × 3, `-ScanMode`), **leitura** acumulada (`-TotalGB`, padrão 4 GB) etc.

### Versão com interface gráfica

Clique duas vezes em `legacy\ace-monitor-ui.cmd` (ou `legacy\ace-disk-monitor.cmd`); a interface é semelhante à da v2, mas os textos dos limites abrangem leitura/escrita/varredura.

### Versão de console

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

Parâmetros comuns (descrição completa nos comentários `.PARAMETER` do cabeçalho do script):

| Parâmetro | Padrão | Descrição |
|---|---|---|
| `-Interval` | 1.0 | Intervalo de amostragem (segundos) |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | Limite de leitura sustentada (MB/s) e número de amostras consecutivas |
| `-SpikeMBps` | 60 | Limite de leitura repentina de um único processo (MB/s) |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | Limite de escrita sustentada (MB/s) e número de amostras consecutivas |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | Limite de IOPS de leitura |
| `-TotalGB` | 4 | Limite de alerta de **leitura** acumulada por sessão (GB) |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | Limite de operações de metadados (para detecção de varredura) |
| `-ScanMode` | true | A detecção de varredura exige satisfazer ao mesmo tempo a leitura sustentada e o limite de metadados |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | Linha de base adaptativa: amostras tranquilas dos N primeiros segundos da sessão (leitura e escrita < 3 MB/s) para calcular `média + coeficiente×desvio padrão` |
| `-CooldownSec` | 12 | Intervalo de repetição do banner de alerta e do som de aviso (segundos) |
| `-DurationSec` | 0 | Sai automaticamente após N segundos (0 = execução contínua) |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | Opcional: monitora também a E/S do `System` (PID 4) (ativado quando >0) |
| `-LogDir` | `.\ace-monitor-logs` | Diretório de logs (`ace-monitor-events.log`, `ace-monitor-samples.csv`) |
| `-NamePattern` / `-PathPattern` | Veja o script | Expressões regulares para identificar processos ACE |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | Silêncio / sem cor / apenas eventos e alertas |
| `-SelfTest` / `-SelfTestScan` | — | Modo de autoverificação: observa apenas o próprio script e gera carga de leitura/escrita/enumeração para verificar a cadeia de alertas; não é para monitoramento diário |

> Nota: no script legacy, o «alerta acumulado» conta a **leitura acumulada**, diferente da «escrita acumulada» da v2.

## Precauções / Limitações conhecidas

1. **Conta apenas a E/S em modo de usuário dos processos ACE**: processos cujo nome/caminho não correspondam não são contabilizados (se o ACE mudar de nome, passará despercebido); a E/S de disco emitida por drivers do kernel ou pelo `System` (PID 4) **não é visível** na versão C# (a versão de console legacy pode observar o System de passagem com `-SystemMBps`, mas apenas de forma grosseira).
2. **`OtherOperationCount` é apenas uma aproximação das «operações de metadados»**: inclui FSCTL, controle de dispositivos, pipes e demais operações que não são leitura/escrita, servindo apenas como referência relativa; na v2 ele não participa mais dos alertas.
3. **A consulta rápida ao kernel depende dos deslocamentos da estrutura x64** (`SYSTEM_PROCESS_INFORMATION`: 0x38 / 0x50 / 0xD0 etc.). O programa se autoverifica na inicialização; se uma futura versão do Windows alterar o layout, ele recorre automaticamente ao WMI (a «Fonte de dados» da interface mostrará isso) sem travar, mas o custo de amostragem será maior.
4. **Intervalo de amostragem anormal** (> 3×Interval, por exemplo por suspensão ou travamento do sistema): descarta essa amostra e reconstrói a linha de base, evitando que a diferença de bytes de um intervalo longo seja calculada como velocidade instantânea alta.
5. **Fechar ≠ sair**: clicar no × da janela apenas a oculta na bandeja; para sair use o menu de contexto da bandeja; o programa é de instância única.
6. **Aviso de exe não assinado**: a primeira execução pode acionar o SmartScreen ou um falso positivo do antivírus (o programa lê os contadores de E/S de processos e grava a chave Run do HKCU). Recomenda-se ler o código-fonte e compilar você mesmo com `build-exe.cmd`; o `.gitignore` padrão do repositório ignora o exe gerado.
7. **Sem interface de configurações para os limites**: os três limites de escrita podem ser sobrescritos pelo registro (veja «Regras de alerta e limites»); os demais parâmetros exigem alterar o código-fonte e recompilar.
8. **Limpeza automática de logs**: localizados em `%LOCALAPPDATA%\AceDiskMonitor\log\`, um arquivo por dia; na inicialização, logs com mais de 30 dias são excluídos, e uma mesma exceção é registrada no máximo uma vez por minuto.
9. **Apenas Windows**: não é compatível com macOS / Linux.
10. **`build-exe.cmd` é um script em ASCII puro** (para evitar caracteres corrompidos no cmd com diferentes páginas de código), o arquivo de saída chama-se `ACE-Disk-Monitor.exe` e pode ser renomeado conforme necessário; o `ace-monitor-ui.ps1` do legacy é UTF-8 com BOM (necessário para o PowerShell 5.1 reconhecer o chinês).
11. **Lembrete de conformidade**: ao publicar no GitHub, observe que o projeto se posiciona como uma ferramenta de «observação de E/S de disco / diagnóstico da vida útil de escrita do SSD», evite descrições como «contornar, quebrar, ocultar, combater o anti-cheat»; não envie nenhum arquivo do jogo, driver ou material de engenharia reversa.

## Dicas para desenvolvimento adicional

- Para monitorar outros programas: altere as expressões regulares `NameRe` / `PathRe` em `AceProcessSampler`, ou adicione palavras-chave ao array de strings `ExtraKeywords` (atualmente não exposto na interface).
- Para mudar a lógica de alertas/limites/UI: veja a área de campos de `MainForm` (limites), `BuildUI()` (interface) e `ProcessSample()` (avaliação e atualização).
- Para trocar o ícone: altere `make-icon.py`, execute `python make-icon.py` e recompile.

## Licença

[MIT](LICENSE) © 2026 Lingxiaorui
