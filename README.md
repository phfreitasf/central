# Central

App de bandeja pro Windows 11 que junta num lugar só a **bateria do mouse sem fio** e o **controle das telas**: ligar e desligar monitores e TV, e ajustar o brilho.

![Janela da Central](docs/preview.png)

## Recursos

**Bateria do mouse**
- Ícone na bandeja com a % e uma barrinha de nível, desenhado pixel a pixel pra ficar nítido em 16×16
- Clique no ícone: painel com a %, a barra e a hora da última leitura
- Notificação quando a bateria cai pra 20% e pra 10%
- Mouses suportados:
  - **Redragon King Ultra M999**, pelo receptor 2.4 GHz `VID_320F` / `PID_226F`
  - Teclados e mouses **Logitech** em receptor Unifying, Nano ou Lightspeed, via HID++

**Telas**
- Um clique no ícone das telas abre um painel rápido. Cada tela tem um interruptor de liga e desliga e um controle de brilho
- Botão direito: menu simples com as telas
- Ao ligar ou desligar uma tela, o Windows volta pra disposição que ele lembra pra aquele conjunto de telas (posição e resolução). É o mesmo comportamento das Configurações de Vídeo
- Brilho por DDC/CI, nos monitores que aceitam. Muitas TVs não aceitam pelo HDMI; nelas o controle não aparece
- Não deixa desligar a última tela ligada

**Janela da Central**
- Cartões no estilo dos Ajustes do Windows 11, com tema claro e escuro e a cor de destaque do sistema
- Mostra ou esconde cada ícone da bandeja. Se todos estiverem escondidos, aparece um ícone próprio da Central
- Iniciar com o Windows, só na bandeja

## Instalação

Requisitos: Windows 10 ou 11 com o .NET Framework 4.x, que já vem no Windows. Não precisa de administrador.

```powershell
git clone https://github.com/phfreitasf/central
cd central
powershell -ExecutionPolicy Bypass -File build.ps1
.\bin\Central.exe
```

Abrir o `Central.exe` de novo com ele já rodando só traz a janela pra frente. Fechar a janela deixa a Central na bandeja; pra sair, use o botão direito num ícone.

## Linha de comando

Pra criar atalhos:

```
Central.exe --listar
Central.exe --alternar "MULTILASER"
Central.exe --ligar "LG"
Central.exe --desligar "LG"
```

O nome pode ser só um pedaço, sem diferenciar maiúsculas.

## Como funciona

| Parte | Como |
|---|---|
| Telas | API CCD do Windows (`QueryDisplayConfig` / `SetDisplayConfig`). Ao ligar, primeiro pede a disposição salva (`SDC_TOPOLOGY_SUPPLIED`). Se não houver, mantém as telas atuais e deixa o Windows escolher o modo da nova |
| Brilho | DDC/CI pelo `dxva2.dll`, código VCP `0x10`. O valor é convertido pra % usando o máximo informado por cada monitor |
| Redragon M999 | Canal HID vendor `MI_01 & COL02` (Usage Page `0xFF1C`). Envia `04 1C 00 1A 02`, e a resposta traz a % no 9º byte. Se o mouse não responder, manda a sequência de inicialização do app oficial, que só lê dados e não grava nada |
| Logitech | HID++ 2.0: feature `0x1004` (Unified Battery) ou `0x1000` (Battery Status) |

O protocolo da Redragon está detalhado em [redragon-m999-battery](https://github.com/phfreitasf/redragon-m999-battery).

As configurações ficam em `HKCU\Software\Central`. As leituras de bateria vão pro `log.txt`, ao lado do `.exe`.

## Código

- `src/Hardware.cs`: HID, bateria, telas e brilho
- `src/Visual.cs`: tema, painel de bateria e ícones pixel
- `src/Central.cs`: janela, painel das telas, bandeja e configurações

## Licença

MIT. Projeto não oficial, sem relação com a Redragon, a Logitech ou os fabricantes dos monitores.
