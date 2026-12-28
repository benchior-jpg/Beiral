# Beiral

Uma pílula de vidro escuro no topo da tela do Windows. Em repouso mostra a hora e o clima, e abre um painel rápido quando o mouse passa por cima.

![Windows 10 e 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
![C# e WPF](https://img.shields.io/badge/C%23-WPF-68217A)
![Sem dependências externas](https://img.shields.io/badge/depend%C3%AAncias-nenhuma-2ea44f)
[![Licença MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-E0AA6E)](LICENSE)

![Ilustração do Beiral em repouso e aberto](docs/preview.svg)

## O que tem no painel

| Recurso | Como usar |
| --- | --- |
| Ações rápidas | Capturar a tela, manter o PC acordado, mudo e bloquear |
| Timer | 5, 15 ou 25 minutos, com a contagem visível na pílula |
| Notificações do Windows | Aparecem na própria pílula, e um clique abre o app |
| Mídia | Faixa atual, voltar, pausar e avançar |
| Textos copiados | Clique para copiar de novo, botão direito para fixar até 3 |
| Prints recentes | Clique copia a imagem, o ícone de pasta mostra o arquivo no Explorer |
| Bateria | Aparece em notebooks e avisa quando chega a 20% |

A engrenagem abre as configurações, onde dá para iniciar com o Windows, escolher a cor de destaque, definir a cidade do clima e ligar ou desligar cada parte. A pílula também pode se esconder quando há um jogo ou vídeo em tela cheia.

## Instalar

Funciona no Windows 10 (1809 ou mais novo) e no Windows 11. O script usa o compilador que já vem com o .NET Framework 4, então não é preciso instalar o Visual Studio.

```powershell
git clone https://github.com/benchior-jpg/Beiral.git
cd Beiral
powershell -ExecutionPolicy Bypass -File src\build.ps1
.\Beiral.exe
```

Para atualizar, saia do app em Configurações → Sobre → Sair do Beiral antes de compilar de novo.

Para ver as notificações do Windows na pílula, use o botão "Permitir acesso às notificações" nas configurações.

## Privacidade

O histórico de textos fica só na memória e some quando o app fecha. Os textos que você fixar são a exceção, pois vão para o arquivo de configurações sem criptografia. Conteúdo que gerenciadores de senha marcam como privado é ignorado.

A opção de salvar imagens copiadas vem desligada. Quando ligada, ela grava em disco as imagens que passam pela área de transferência, e uma pasta dentro do OneDrive envia esses arquivos para a nuvem.

O clima consulta o [wttr.in](https://wttr.in), que enxerga seu IP ou a cidade informada. Ele pode ser desligado.

As configurações ficam em `%APPDATA%\Beiral\config.json`.

## API local

Outros programas podem mandar avisos para a pílula. O servidor escuta apenas em `127.0.0.1` e recusa requisições vindas de páginas web.

```powershell
Invoke-RestMethod -Method Post http://127.0.0.1:47830/notify -ContentType application/json `
  -Body '{"app":"Build","sender":"Terminal","message":"Terminou!"}'
```

Há também `GET /health`, `POST /settings` e `POST /quit`.

## Estrutura

```
src/Beiral.cs     pílula, painel e API local
src/Settings.cs   configurações e a janela que as edita
src/build.ps1     compila o Beiral.exe
```

## Licença

[MIT](LICENSE) © 2026 Gabriel Benicio Santos Almeida
