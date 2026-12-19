namespace TheST.Machine.Chips;

/// <summary><see cref="IDiskView"/> over the disk chip's live DMA, FDC and both drives.</summary>
public sealed partial class Disk : IDiskView
{
    int IDiskView.BytesInSector => _bytesInSector;
    uint IDiskView.DmaAddress => _scu.DmaAddress;
    bool IDiskView.DmaWrite => _scu.DmaWrite;
    bool IDiskView.DmaError => _dmaError;
    IFloppyView IDiskView.Fdc => _fdc;
    IDriveView IDiskView.Drive0 => _drives[0];
    IDriveView IDiskView.Drive1 => _drives[1];
}
