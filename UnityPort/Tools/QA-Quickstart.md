# Scadryk para Windows — teste automatizado da campanha

Extraia o ZIP em um Windows separado de 64 bits. Mantenha todos os arquivos na mesma pasta. O teste usa uma build de desenvolvimento e não requer Unity Editor.

O executável usa o perfil próprio **ScadrykUnity QA**. O script confere o perfil antes de iniciar para proteger os saves e as preferências do jogo normal.

Abra o PowerShell na pasta extraída e rode:

```powershell
.\Invoke-CampaignSmoke.ps1 -BuildDirectory . -LogPath .\ScadrykCampaignSmoke.log
```

Use um nome de log novo a cada tentativa. O teste deve terminar em até 10 minutos. A aprovação exige saída zero, os marcos das nove salas e dos três poderes em ordem e o registro de vitória no log. Entregue o log completo, inclusive se falhar, junto de **SCADRYK_BUILD_INFO.txt**.

Para registrar imagens, use um Windows com sessão gráfica e acrescente `-CaptureDirectory .\Capturas` a uma execução nova. Deixe a janela ativa durante o teste. A pasta precisa ser nova e recebe uma imagem de cada sala, do Arauto e do desfecho. Envie as capturas junto ao log e ao manifesto.

Para conferir um retorno que já foi gravado, use `-ValidateEvidenceOnly` com `-BuildDirectory` apontando para a pasta do manifesto e `-LogPath` apontando para o log existente. Acrescente `-ExpectedCommit` com o hash de 12 caracteres do manifesto e, se houver imagens, indique a pasta existente com `-CaptureDirectory`. Esse modo só lê os arquivos. A inspeção da imagem em si continua separada.
