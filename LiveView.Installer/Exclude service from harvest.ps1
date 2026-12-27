# Removes the files from the harvested file list that are not installed as simple files:
# LiveView.Recorder.exe: RecorderService.wxs installs it in the component that installs the service.
# LiveView.Webcam.dll: Webcam.wxs installs it in the component that registers its class.
# plugins.dat: VLC writes it when it runs on the computer that builds the installer, and the installation writes its own (VlcPluginCache.wxs).
param(
    [string]$FilesWxs = (Join-Path $PSScriptRoot 'LiveViewFiles.wxs')
)

$ErrorActionPreference = 'Stop'
$xml = New-Object System.Xml.XmlDocument
$xml.PreserveWhitespace = $true
$xml.Load($FilesWxs)
$ns = New-Object System.Xml.XmlNamespaceManager($xml.NameTable)
$ns.AddNamespace('w', 'http://wixtoolset.org/schemas/v4/wxs')

foreach ($file in 'LiveView.Recorder.exe', 'LiveView.Webcam.dll', 'plugins.dat') {
    $component = $xml.SelectSingleNode("//w:Component[w:File[substring(@Source, string-length(@Source) - string-length('\$file') + 1) = '\$file']]", $ns)
    if ($component -eq $null) {
        Write-Host "$file is not in the harvested files."
        continue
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
    Write-Host "$file ($id) removed from $FilesWxs."
}
