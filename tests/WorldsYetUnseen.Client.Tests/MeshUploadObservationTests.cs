using System.Text;
using System.Text.Json.Nodes;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Client.Tests;

internal static class MeshUploadObservationTests
{
    private static MeshUploadObservation Sample()=>new(1,1,"mesh-upload-observation","cumulative-owner-lifetime",
        "Movement/sample0",1234,"r09-renderer-epoch",7,1234567,10000000,true,true,
        1,1,1,2,2,2,2,2,0,false,false,9007199254740993UL,ulong.MaxValue-1,2,1);

    internal static void ScalarRoundtripIsLosslessAndCultureIndependent()
    {
        var previous=System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            var sample=Sample();
            var bytes=MeshUploadObservationContract.WriteR09(sample);
            Check(MeshUploadObservationContract.TryReadR09(bytes,out var decoded)&&decoded==sample,"lossless scalar roundtrip");
            Check(decoded.CreatedBufferWidthBytes==ulong.MaxValue-1&&decoded.SuccessfulMeshBufferCreations==9007199254740993UL,
                "counters above double exact range retained");
            Check(Encoding.UTF8.GetString(bytes).Contains("18446744073709551614",StringComparison.Ordinal),"decimal ulong preserved");
            var sky=sample with {OwnerDomain="sky-measurement-observer"};
            var skyBytes=MeshUploadObservationContract.WriteSky(sky);
            Check(Encoding.UTF8.GetString(skyBytes).StartsWith("PACKAGE G MEASURE ",StringComparison.Ordinal),"actual Sky envelope");
            Check(MeshUploadObservationContract.TryReadSky(skyBytes,out decoded)&&decoded==sky,"Sky scalar roundtrip");
            Check(MeshUploadObservationContract.TryReadLine(skyBytes,out decoded)&&decoded==sky,"shared strict reader accepts Sky mesh kind");
            Check(bytes.Length<=MeshUploadObservationContract.MaximumLineBytes&&skyBytes.Length<=MeshUploadObservationContract.MaximumLineBytes,
                "line bound includes both envelopes");
            foreach(var envelope in new[]{bytes,skyBytes})
            {
                var boundary=new byte[MeshUploadObservationContract.MaximumLineBytes];
                envelope.CopyTo(boundary,0);boundary.AsSpan(envelope.Length).Fill((byte)' ');
                Check(MeshUploadObservationContract.TryReadLine(boundary,out _),"inclusive envelope byte boundary");
                Check(!MeshUploadObservationContract.TryReadLine([..boundary,(byte)' '],out _),"one byte over bound refused");
                using var boundaryStream=new MemoryStream([..boundary,13,10]);
                Check(new MeshUploadObservationReader().Read(boundaryStream).Length==1,"CRLF does not consume content allowance");
            }
        }
        finally {System.Globalization.CultureInfo.CurrentCulture=previous;}
    }

    internal static void StrictSchemaRejectsMissingDuplicateUnknownAndNumericCoercion()
    {
        var json=Encoding.UTF8.GetString(MeshUploadObservationContract.WriteJson(Sample()));
        Reject(json.Replace("\"schemaVersion\":1,","",StringComparison.Ordinal));
        Reject(json[..^1]+",\"schemaVersion\":1}");
        Reject(json[..^1]+",\"unexpected\":0}");
        foreach(var bad in new[]{"-1","1.0","1e0","18446744073709551616","\"2\"","true"})
            Reject(json.Replace("\"mapAttempts\":2","\"mapAttempts\":"+bad,StringComparison.Ordinal));
        foreach(var field in new[]{"schemaVersion","producerVersion","available","successfulMaps"})
        {
            var node=JsonNode.Parse(json)!.AsObject();node.Remove(field);Reject(node.ToJsonString());
        }
        Reject(json.Replace("\"producerVersion\":1","\"producerVersion\":2",StringComparison.Ordinal));
        Check(!MeshUploadObservationContract.TryReadJson(new byte[MeshUploadObservationContract.MaximumLineBytes+1],out _),"line byte bound");
        Reject("{\"x\":{\"y\":{\"z\":0}}}");
        Reject("not json");
    }

    internal static void UnknownIsNotZeroAndOverflowIsNotUsable()
    {
        var unknown=Sample() with {Available=false,Usable=false,FrameSequence=null,PresentedSequence=null,RetiredPresentSequence=null,
            DrawFence=null,PresentFence=null,RetiredPresentFence=null,SubmittedFence=null,CompletedFence=null,Custody=null,
            LedgerOverflowed=null,LedgerHasUnknownSizes=null,SuccessfulMeshBufferCreations=null,CreatedBufferWidthBytes=null,MapAttempts=null,SuccessfulMaps=null};
        Check(MeshUploadObservationContract.TryReadR09(MeshUploadObservationContract.WriteR09(unknown),out var value)&&
            !value.Available&&value.CreatedBufferWidthBytes is null,"missing snapshot must not turn into zero");
        var overflow=Sample() with {LedgerOverflowed=true,Usable=false};
        Check(MeshUploadObservationContract.TryReadR09(MeshUploadObservationContract.WriteR09(overflow),out value)&&!value.Usable,
            "overflow retains diagnostic counters but is not usable");
        var invalid=JsonNode.Parse(Encoding.UTF8.GetString(MeshUploadObservationContract.WriteJson(unknown)))!;
        invalid["createdBufferWidthBytes"]=0;Reject(invalid.ToJsonString());
        invalid=JsonNode.Parse(Encoding.UTF8.GetString(MeshUploadObservationContract.WriteJson(overflow)))!;
        invalid["usable"]=true;Reject(invalid.ToJsonString());
    }

    internal static void OwnersRemainSeparateAndReaderIsBounded()
    {
        var reader=new MeshUploadObservationReader();var sample=Sample();
        Check(reader.TryAcceptLine(MeshUploadObservationContract.WriteR09(sample),out _),"first identity");
        Check(!reader.TryAcceptLine(MeshUploadObservationContract.WriteR09(sample),out _),"duplicate identity refused");
        Check(!reader.TryAcceptLine(MeshUploadObservationContract.WriteSky(sample),out _),"same identity under another envelope is still duplicate");
        foreach(var distinct in new[]{sample with {OwnerValue=8},sample with {Pid=1235},
            sample with {OwnerDomain="sky-measurement-observer"}})
            Check(reader.TryAcceptLine(MeshUploadObservationContract.WriteR09(distinct),out var decoded)&&decoded==distinct,"owner/pid/domain retained without deltas");
        Check(MeshUploadObservationContract.DiagnosticStatus=="DIAGNOSTIC_ONLY","decoder cannot assert qualification");
        foreach(var old in new[]{"WYU RESOURCE 1 {}","WYU GPU 1 {}","PACKAGE G MEASURE {\"kind\":\"resource\"}"})
            Check(!MeshUploadObservationContract.TryReadLine(Encoding.UTF8.GetBytes(old),out _),"old families are not reclassified or broadly ignored");
        var oldSky=Encoding.UTF8.GetString(MeshUploadObservationContract.WriteSky(sample)).Replace("mesh-upload-observation","resource",StringComparison.Ordinal);
        Check(!MeshUploadObservationContract.TryReadLine(Encoding.UTF8.GetBytes(oldSky),out _),"fully populated old Sky resource kind is refused");
        var first=MeshUploadObservationContract.WriteR09(sample);
        var second=MeshUploadObservationContract.WriteSky(sample with {OwnerValue=8,OwnerDomain="sky-measurement-observer"});
        using var validStream=new MemoryStream([..first,13,10,..second,10]);
        var streamRecords=new MeshUploadObservationReader().Read(validStream);
        Check(streamRecords.Length==2&&streamRecords[0].Identity!=streamRecords[1].Identity,"stream preserves separate R09/Sky owners");
        using var empty=new MemoryStream();
        try { _=new MeshUploadObservationReader().Read(empty);throw new InvalidOperationException("empty observations accepted"); }
        catch(InvalidDataException) { }
        using var unrelatedSky=new MemoryStream(Encoding.UTF8.GetBytes(oldSky));
        try { _=new MeshUploadObservationReader().Read(unrelatedSky);throw new InvalidOperationException("old Sky resource stream accepted"); }
        catch(InvalidDataException) { }
        using var tooLong=new MemoryStream(new byte[MeshUploadObservationContract.MaximumLineBytes+1]);
        try { _=new MeshUploadObservationReader().Read(tooLong);throw new InvalidOperationException("unbounded line accepted"); }
        catch(InvalidDataException) { }
        var bounded=new MeshUploadObservationReader();
        for(var i=0;i<MeshUploadObservationContract.MaximumRecords;i++)
            Check(bounded.TryAcceptLine(MeshUploadObservationContract.WriteR09(sample with {CaptureQpc=i}),out _),"bounded records admitted");
        Check(!bounded.TryAcceptLine(MeshUploadObservationContract.WriteR09(sample with {CaptureQpc=MeshUploadObservationContract.MaximumRecords}),out _),"record cap");
    }

    private static void Reject(string json)=>Check(!MeshUploadObservationContract.TryReadJson(Encoding.UTF8.GetBytes(json),out _),"invalid observation accepted");
    private static void Check(bool success,string message){if(!success)throw new InvalidOperationException(message);}
}
