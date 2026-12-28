using System.Diagnostics;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>Scalar extraction only; does not retain a snapshot, read the renderer or infer a GPU owner.</summary>
internal static class MeshUploadObservationCapture
{
    internal static MeshUploadObservation FromSnapshot(in D3D12ResourceSnapshot snapshot,bool available,
        string observationPoint,string ownerDomain,ulong ownerValue,long captureQpc)
    {
        var uploads=available?snapshot.MeshUploads:default;
        return new(1,1,"mesh-upload-observation","cumulative-owner-lifetime",observationPoint,
            Environment.ProcessId,ownerDomain,ownerValue,captureQpc,Stopwatch.Frequency,available,
            available&&!snapshot.LedgerOverflowed&&!snapshot.LedgerHasUnknownSizes&&snapshot.Custody==D3D12CustodyStatus.None,
            available?snapshot.FrameSequence:null,available?snapshot.PresentedSequence:null,available?snapshot.RetiredPresentSequence:null,
            available?snapshot.DrawFence:null,available?snapshot.PresentFence:null,available?snapshot.RetiredPresentFence:null,
            available?snapshot.SubmittedFence:null,available?snapshot.CompletedFence:null,available?(uint)snapshot.Custody:null,
            available?snapshot.LedgerOverflowed:null,available?snapshot.LedgerHasUnknownSizes:null,
            available?uploads.SuccessfulMeshBufferCreations:null,available?uploads.CreatedBufferWidthBytes:null,
            available?uploads.MapAttempts:null,available?uploads.SuccessfulMaps:null);
    }
}
