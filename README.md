# Deck PC

Transforme um celular Android antigo em um **Stream Deck para o seu PC com Windows**. O celular mostra uma grade de botões (abrir programas, sites, atalhos de teclado) e também pode servir de **microfone**, **alto-falante** e **webcam** do computador.

Feito e testado com um LG K22 (Android 10), mas deve funcionar em qualquer Android 5.0 ou mais novo.

## Como funciona

```
 Celular (APK)  <── cabo USB (adb reverse) ou Wi-Fi ──>  PC (DeckPC.exe)
  botões, mic, som, câmera                       servidor HTTP na porta 8765
```

- **DeckPC.exe** é um programa Windows com janela, onde você cria e edita os botões. Ele fica na bandeja do sistema e pode iniciar com o Windows.
- **DeckPC.apk** é o aplicativo do celular, com interface nativa (grade de 3 colunas × 2 linhas por padrão, que você pode mudar, ícones, páginas deslizáveis).
- A conexão é protegida por um **PIN** que o PC gera na primeira vez que abre.

## Recursos

- Botões que abrem **programas**, **links** ou enviam **atalhos de teclado**.
- Ícones personalizados: escolha ou arraste uma imagem PNG, JPEG etc.
- Tamanho da grade (colunas e linhas) controlado pelo PC.
- Funciona por **cabo USB** ou pela **rede Wi-Fi**.
- **Microfone do celular → PC** (aparece como microfone nos programas com um cabo de áudio virtual).
- **Som do PC → alto-falante do celular.**
- **Câmera do celular → PC** (aparece como webcam nos programas com a câmera virtual do OBS).

## Instalação (para usar)

Baixe o `DeckPC.exe` e o `DeckPC.apk` na aba **Releases** do repositório.

**Requisitos no PC:** Windows 10 ou 11 (64 bits) com o [.NET 8 Runtime](https://dotnet.microsoft.com/download/dotnet/8.0). Instale o **.NET Desktop Runtime** e o **ASP.NET Core Runtime**, os dois na versão 8.

1. Abra o `DeckPC.exe`. Anote o **PIN** e o endereço mostrados na janela.
2. Instale o `DeckPC.apk` no celular (permita instalar de fontes desconhecidas).
3. No app, informe o endereço do PC e o PIN.

### Conectar por cabo USB

1. Baixe o [SDK Platform-Tools](https://developer.android.com/tools/releases/platform-tools) (contém o `adb`), extraia e copie `adb.exe`, `AdbWinApi.dll` e `AdbWinUsbApi.dll` para a mesma pasta do `DeckPC.exe`.
2. No celular, ative a **depuração USB**, conecte o cabo e toque em **Permitir**.
3. No Deck PC, clique em **Conectar via cabo USB (adb)**.
4. No app do celular, use o endereço `localhost:8765` e o PIN mostrado no PC.

Se desconectar o cabo, clique no botão de novo.

### Conectar por Wi-Fi

Use o endereço IP do PC na rede, por exemplo `192.168.0.10:8765`. O celular e o PC precisam estar na mesma rede, e o Firewall do Windows deve permitir a porta 8765.

## Microfone e webcam nos programas

O Windows só mostra um microfone ou uma webcam se existir um **driver** que os represente. Um programa comum não consegue criar isso, então o Deck PC usa ferramentas gratuitas de terceiros:

| Recurso | O que instalar | Como o Deck PC ajuda |
|---|---|---|
| Microfone | [VB-Cable](https://vb-audio.com/Cable/) | Detecta o cabo e envia o microfone do celular para o `CABLE Input`. Nos programas, escolha `CABLE Output` como microfone. |
| Webcam | [OBS Studio](https://obsproject.com/) | O botão **Configurar o OBS automaticamente** cria a cena com a câmera e abre o OBS com a câmera virtual ligada. Nos programas, escolha `OBS Virtual Camera`. |

Tudo fica em **Dispositivos do celular**, na janela do Deck PC. Cada dispositivo começa desligado e você liga o que quiser.

### Dicas de som
- O som do PC enviado ao celular acompanha a **saída padrão do Windows** e troca sozinho se você mudar a saída.
- Não deixe a saída padrão do Windows no cabo virtual: o microfone do celular entra nesse mesmo cabo e a sua voz voltaria no alto-falante do celular (eco). O Deck PC evita capturar o cabo do microfone e avisa na janela quando isso acontece.

## Compilar a partir do código

### PC (`DeckPC/`)

Requisitos: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
cd DeckPC
dotnet publish -c Release -o ..\dist
```

É um projeto C# com WinForms e ASP.NET Core (Kestrel). O áudio usa [NAudio](https://github.com/naudio/NAudio).

### Celular (`DeckApp/`)

O app usa só o Android puro (sem Gradle nem AndroidX). Requisitos: JDK 17 em `C:\Program Files\Microsoft\jdk-17*` e o Android SDK em `%LOCALAPPDATA%\Android\Sdk` com `build-tools 34.0.0` e `platforms\android-34`.

```powershell
powershell -ExecutionPolicy Bypass -File DeckApp\build.ps1
```

O APK sai em `dist\DeckPC.apk`, assinado com uma chave de teste que o script cria na primeira vez. Se quiser publicar o app, assine com uma chave sua.

## Estrutura

```
DeckPC/    programa do Windows (C#): servidor, janela, tray, integração com OBS
DeckApp/   aplicativo Android (Java): grade de botões, microfone, som e câmera
```

## Segurança

- O servidor aceita conexões da rede local e exige o **PIN** em todas as chamadas. Use em redes de confiança.
- Os botões podem abrir programas no PC. Por isso, não compartilhe o PIN.
- A configuração (incluindo o PIN) fica em `%APPDATA%\DeckPC\config.json` e não deve ser enviada ao GitHub.

## Limitações conhecidas

- Somente Windows no PC.
- Microfone e webcam dependem de VB-Cable e OBS, como explicado acima.
- A câmera do Android pode ser liberada pelo sistema. O app reabre a câmera sozinho depois de alguns segundos.
