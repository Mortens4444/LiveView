# Removes LiveView.Recorder.exe from the harvested file list: RecorderService.wxs installs it in the component that installs the service.
param(
    [string]$FilesWxs = (Join-Path $PSScriptRoot 'LiveViewFiles.wxs')
)

$ErrorActionPreference = 'Stop'
$xml = New-Object System.Xml.XmlDocument
$xml.PreserveWhitespace = $true
$xml.Load($FilesWxs)
$ns = New-Object System.Xml.XmlNamespaceManager($xml.NameTable)
$ns.AddNamespace('w', 'http://wixtoolset.org/schemas/v4/wxs')

$component = $xml.SelectSingleNode("//w:Component[w:File[substring(@Source, string-length(@Source) - string-length('\LiveView.Recorder.exe') + 1) = '\LiveView.Recorder.exe']]", $ns)
if ($component -eq $null) {
    Write-Host 'LiveView.Recorder.exe is not in the harvested files.'
    exit 0
}

$id = $component.GetAttribute('Id')
foreach ($node in @($component) + @($xml.SelectNodes("//w:ComponentRef[@Id='$id']", $ns))) {
    $previous = $node.PreviousSibling
    [void]$node.ParentNode.RemoveChild($node)
    # The indentation before the removed element.
    if ($previous -ne $null -and $previous.NodeType -eq [System.Xml.XmlNodeType]::Whitespace) {
        [void]$previous.ParentNode.RemoveChild($previous)
    }
}

$xml.Save($FilesWxs)
Write-Host "LiveView.Recorder.exe ($id) removed from $FilesWxs."
