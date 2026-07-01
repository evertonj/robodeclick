# ArduinoWebController

Aplicação web local em ASP.NET Core 8 Razor Pages para controlar um Arduino Uno pela porta serial usando SignalR em tempo real.

## Recursos

- Interface web sem React, Angular ou Vue.
- Comunicação serial com `System.IO.Ports`.
- SignalR para status, comandos, respostas e log em tempo real.
- Fila de comandos no backend.
- Apenas um comando por vez é enviado ao Arduino.
- A fila aguarda `OK` antes de enviar o próximo comando.
- Em erro ou timeout, a fila é interrompida e limpa.
- Posição X/Y estimada só é atualizada depois de `OK`.
- Listagem de portas seriais disponíveis.
- Proteção contra múltiplos cliques rápidos no canvas.
- Controle manual X/Y por setas, com deslocamento de 1 mm por clique.

## Estrutura

```text
ArduinoWebController/
  Program.cs
  ArduinoWebController.csproj
  Hubs/ArduinoHub.cs
  Models/MachineState.cs
  Services/ArduinoSerialService.cs
  Services/ArduinoCommandQueue.cs
  Pages/Index.cshtml
  Pages/Index.cshtml.cs
  wwwroot/css/site.css
  wwwroot/js/app.js
```

## Requisitos

- Windows 11
- .NET SDK 8 instalado
- Arduino Uno conectado por USB
- Firmware do Arduino recebendo comandos via Serial em `115200` baud

## Como rodar

Abra o PowerShell na pasta do projeto:

```powershell
cd ArduinoWebController
dotnet restore
dotnet run
```

Depois acesse a URL exibida no terminal, normalmente:

```text
http://localhost:5000
```

ou

```text
https://localhost:5001
```

## Uso

1. Abra a página.
2. Selecione a porta serial, por exemplo `COM3`.
3. Confirme o baud rate `115200`.
4. Clique em **Conectar**.
5. Clique em **HOME** para referenciar a máquina.
6. Se necessário, clique em **Zerar posição atual** para marcar `X=0/Y=0`.
7. Configure largura e altura útil em milímetros.
8. Clique no quadrado para mover X/Y até o alvo.
9. Use as setas em **Jog 1 mm** para simular movimentos incrementais:
   - seta para cima: envia `YF1`
   - seta para baixo: envia `YB1`
   - seta para direita: envia `XL1`
   - seta para esquerda: envia `XR1`
   - os botões de jog não aplicam limite lógico de área útil; eles sempre tentam enviar 1 mm na direção escolhida.

## Regra de coordenadas

- Canto inferior esquerdo: `X=0`, `Y=0`.
- Canto superior direito: `X=largura útil`, `Y=altura útil`.
- Ao clicar no canvas, o navegador calcula o destino em milímetros e envia ao backend.
- O backend calcula o delta contra a posição atual estimada.

Exemplo:

```text
currentX = 0
currentY = 0
targetX = 10.5
targetY = 20
```

Fila enviada:

```text
XR10.5
YF20
```

Cada comando é terminado com `\n` no backend.

## Comandos esperados pelo Arduino

```text
XR5   mover X direita 5 mm
XL5   mover X esquerda 5 mm
YF5   mover Y frente 5 mm
YB5   mover Y trás 5 mm
ZU5   subir Z 5 mm
ZD5   descer Z 5 mm
HX    home X
HY    home Y
HZ    home Z
HOME  home completo
SEN   estado dos sensores
```

## Observações

- O timeout padrão por comando é de 8 segundos em `ArduinoCommandQueue`.
- O Arduino deve responder exatamente `OK` ao concluir um comando.
- Qualquer resposta diferente de `OK` é tratada como erro e para a fila.
- O Arduino pode imprimir mensagens intermediárias, como `Movendo YF 20mm`; elas aparecem no log, mas a fila só avança quando chegar `OK`.
- Se o Arduino imprimir `Fim de curso atingido` ou `ERRO`, a fila para e a posição estimada não é avançada.
- O botão **SEN** também espera `OK` depois de imprimir os sensores.
- Se o eixo Y não se mover na direção esperada, confira o mapeamento `YF`/`YB` no firmware. No sketch corrigido desta pasta, `YF` foi ajustado para frente e `YB` para voltar conforme o comportamento observado na máquina.
- O sketch corrigido em `outputs/sketch_jun21a_corrigido` checa o sensor de home apenas quando o eixo se move na direção do home. Isso evita que um sensor de home impeça movimentos para longe dele.
