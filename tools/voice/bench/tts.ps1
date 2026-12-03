param([string]$Out)
$v = New-Object -ComObject SAPI.SpVoice
foreach ($t in $v.GetVoices()) { if ($t.GetDescription() -like '*Hortense*') { $v.Voice = $t } }
$fmt = New-Object -ComObject SAPI.SpAudioFormat
$fmt.Type = 39  # SAFT48kHz16BitMono
$fs = New-Object -ComObject SAPI.SpFileStream
$fs.Format = $fmt
$fs.Open($Out, 3, $false)
$v.AudioOutputStream = $fs
$lines = @("Bonjour, je suis le chat du bac à sable, est-ce que tu m'entends ?", "Je pense que le Mage est une anomalie, votez contre lui ce soir.", "Attends, attends, ce n'est pas moi, j'étais avec la Messagère toute la nuit !", "Un, deux, trois, quatre, cinq, six, sept, huit, neuf, dix.")
foreach ($l in $lines) { $v.Speak($l) | Out-Null; $v.Speak("<silence msec='700'/>", 8) | Out-Null }
$fs.Close()
"voice=" + $v.Voice.GetDescription()
