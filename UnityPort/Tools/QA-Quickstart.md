# Scadryk para Windows — teste automatizado da campanha

Extraia o ZIP em um Windows separado de 64 bits. Mantenha todos os arquivos na mesma pasta. O teste usa uma build de desenvolvimento e não requer Unity Editor.

Abra o PowerShell na pasta extraída e rode:

```powershell
.\Invoke-CampaignSmoke.ps1 -BuildDirectory . -LogPath .\ScadrykCampaignSmoke.log
```

Use um nome de log novo a cada tentativa. O teste deve terminar em até 10 minutos. A aprovação exige saída zero e um registro de vitória no log. Entregue o log completo, inclusive se falhar, junto de **SCADRYK_BUILD_INFO.txt**.
