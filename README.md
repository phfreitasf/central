# Central

App de bandeja pro Windows que mostra a bateria do mouse sem fio, liga e desliga monitores e TV, ajusta o brilho e troca a saída de som.

![Janela da Central](docs/preview.png)

## Modos

- **Filme:** deixa só a TV ligada e manda o som pra ela
- **Mesa:** volta as telas que estavam ligadas antes e o som pra saída de antes, por exemplo o headset

Ficam no topo da janela, no painel das telas e no botão direito do ícone das telas.

Em **TV e som** você escolhe qual tela é a TV e qual saída de som usar em cada modo. A opção **Trocar o som junto com a TV** troca o som também quando você liga ou desliga a TV pelo botão dela.

A saída de som da TV pelo HDMI só aparece uns segundos depois de a TV ligar, então o app espera por ela. A troca da saída padrão usa a mesma interface do painel de Som do Windows (`IPolicyConfig`), que não é documentada, mas é a que apps como o SoundSwitch usam.

## Bateria

- Ícone na bandeja com a % e uma barra de nível
- Clicando no ícone, abre um painel com a % e a hora da última leitura
- Aviso quando a bateria chega em 20% e em 10%
- Funciona com:
  - **Redragon King Ultra M999**, pelo receptor 2.4 GHz (`VID_320F` / `PID_226F`)
  - Teclados e mouses **Logitech** em receptor Unifying, Nano ou Lightspeed (HID++)

## Telas

- Clicando no ícone das telas, abre um painel com um botão de liga e desliga e o brilho de cada tela. O botão direito abre um menu simples
- Ao ligar ou desligar uma tela, o Windows usa a última disposição salva pra aquele conjunto de telas, igual às Configurações de Vídeo
- O brilho usa DDC/CI. Nem toda TV aceita pelo HDMI; nas que não aceitam, o controle não aparece
- Não deixa desligar a última tela ligada

## Janela

- Segue o tema claro ou escuro e a cor de destaque do Windows
- Dá pra esconder cada ícone da bandeja. Se todos ficarem escondidos, aparece um ícone da Central no lugar
- Opção de iniciar com o Windows

## Instalação

Precisa do Windows 10 ou 11 com o .NET Framework 4.x, que já vem instalado. Não precisa de administrador.

```powershell
git clone https://github.com/phfreitasf/central
cd central
powershell -ExecutionPolicy Bypass -File build.ps1
.\bin\Central.exe
```

Com o app já aberto, rodar o `Central.exe` de novo só mostra a janela. Fechar a janela não encerra o app; pra sair, use o menu do ícone na bandeja.

## Linha de comando

```
Central.exe --listar
Central.exe --modo filme
Central.exe --modo mesa
Central.exe --alternar "MULTILASER"
Central.exe --ligar "LG"
Central.exe --desligar "LG"
```

Basta um pedaço do nome, e maiúsculas e minúsculas tanto faz.

## Como funciona

| Parte | Como |
|---|---|
| Telas | API CCD do Windows (`QueryDisplayConfig` / `SetDisplayConfig`). Ao ligar, tenta primeiro a disposição salva (`SDC_TOPOLOGY_SUPPLIED`). Se não houver uma, mantém as telas atuais e deixa o Windows escolher o modo da nova |
| Brilho | DDC/CI pelo `dxva2.dll`, código VCP `0x10`, convertido pra % pelo máximo de cada monitor |
| Redragon M999 | Canal HID vendor `MI_01 & COL02` (Usage Page `0xFF1C`). Envia `04 1C 00 1A 02`; o 9º byte da resposta é a %. Se não houver resposta, manda a mesma sequência de inicialização do app oficial, que só faz leituras |
| Logitech | HID++ 2.0, feature `0x1004` (Unified Battery) ou `0x1000` (Battery Status) |

Mais detalhes do protocolo da Redragon em [redragon-m999-battery](https://github.com/phfreitasf/redragon-m999-battery).

As configurações ficam em `HKCU\Software\Central`, e as leituras de bateria vão pro `log.txt`, ao lado do `.exe`.

## Código

- `src/Hardware.cs`: HID, bateria, telas e brilho
- `src/Visual.cs`: tema, painel da bateria e ícones
- `src/Modos.cs`: saída de som e modos Mesa e Filme
- `src/Central.cs`: janela, painel das telas, bandeja e configurações

## Licença

MIT. Projeto independente, sem ligação com a Redragon, a Logitech ou os fabricantes dos monitores.
