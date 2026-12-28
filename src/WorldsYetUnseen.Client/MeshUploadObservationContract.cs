using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorldsYetUnseen.Client;

// Scalar values only. Neither owner domain identifies a native GpuDevice owner. No snapshot is retained.
internal readonly record struct MeshUploadObservation(int SchemaVersion,int ProducerVersion,string Kind,string Scope,
    string ObservationPoint,int Pid,string OwnerDomain,ulong OwnerValue,long CaptureQpc,long QpcFrequency,
    bool Available,bool Usable,ulong? FrameSequence,ulong? PresentedSequence,ulong? RetiredPresentSequence,
    ulong? DrawFence,ulong? PresentFence,ulong? RetiredPresentFence,ulong? SubmittedFence,ulong? CompletedFence,
    uint? Custody,bool? LedgerOverflowed,bool? LedgerHasUnknownSizes,ulong? SuccessfulMeshBufferCreations,
    ulong? CreatedBufferWidthBytes,ulong? MapAttempts,ulong? SuccessfulMaps)
{
    internal string Identity => string.Create(CultureInfo.InvariantCulture,
        $"{Pid}|{OwnerDomain}|{OwnerValue}|{ObservationPoint}|{CaptureQpc}");
}

/// <summary>
/// Version-1 diagnostic transport only: cumulative owner-lifetime counters, never per-frame allocation,
/// bytes written/copied, completed GPU work, phase peaks or WDDM usage. No deltas or qualification PASS.
/// Writer produces bounded bytes without I/O; offline consumers must bound input before parsing.
/// </summary>
internal static class MeshUploadObservationContract
{
    internal const int MaximumLineBytes=8192;
    internal const int MaximumRecords=4096;
    internal const string Prefix="WYU MESH OBSERVATION 1 ";
    internal const string SkyPrefix="PACKAGE G MEASURE ";
    private static readonly int MaximumEnvelopeBytes=Math.Max(Encoding.UTF8.GetByteCount(Prefix),Encoding.UTF8.GetByteCount(SkyPrefix));
    internal const string DiagnosticStatus="DIAGNOSTIC_ONLY";
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        MaxDepth=2
    };
    private static readonly HashSet<string> Fields=new(StringComparer.Ordinal)
    {
        "schemaVersion","producerVersion","kind","scope","observationPoint","pid","ownerDomain","ownerValue",
        "captureQpc","qpcFrequency","available","usable","frameSequence","presentedSequence","retiredPresentSequence",
        "drawFence","presentFence","retiredPresentFence","submittedFence","completedFence","custody","ledgerOverflowed",
        "ledgerHasUnknownSizes","successfulMeshBufferCreations","createdBufferWidthBytes","mapAttempts","successfulMaps"
    };
    private static readonly HashSet<string> NonNumbers=new(StringComparer.Ordinal)
    {
        "kind","scope","observationPoint","ownerDomain","available","usable","ledgerOverflowed","ledgerHasUnknownSizes"
    };

    internal static byte[] WriteJson(in MeshUploadObservation value)
    {
        if(!Valid(value))throw new ArgumentException("Inconsistent mesh observation.",nameof(value));
        var bytes=JsonSerializer.SerializeToUtf8Bytes(value,Options);
        if(bytes.Length>MaximumLineBytes-MaximumEnvelopeBytes)throw new InvalidOperationException("Observation exceeds line bound.");
        return bytes;
    }

    internal static byte[] WriteR09(in MeshUploadObservation value)=>WriteEnvelope(value,Prefix);
    internal static byte[] WriteSky(in MeshUploadObservation value)=>WriteEnvelope(value,SkyPrefix);

    private static byte[] WriteEnvelope(in MeshUploadObservation value,string envelope)
    {
        var json=WriteJson(value);
        var result=new byte[Encoding.UTF8.GetByteCount(envelope)+json.Length];
        var written=Encoding.UTF8.GetBytes(envelope,result);
        json.CopyTo(result.AsSpan(written));
        return result;
    }

    internal static bool TryReadR09(ReadOnlySpan<byte> line,out MeshUploadObservation value)
    {
        value=default;
        return line.Length<=MaximumLineBytes && line.StartsWith("WYU MESH OBSERVATION 1 "u8) &&
            TryReadJson(line["WYU MESH OBSERVATION 1 "u8.Length..],out value);
    }

    internal static bool TryReadSky(ReadOnlySpan<byte> line,out MeshUploadObservation value)
    {
        value=default;
        return line.Length<=MaximumLineBytes && line.StartsWith("PACKAGE G MEASURE "u8) &&
            TryReadJson(line["PACKAGE G MEASURE "u8.Length..],out value);
    }

    // Only the two exact new-record envelopes. No raw-log ignore rule or legacy-family routing.
    internal static bool TryReadLine(ReadOnlySpan<byte> line,out MeshUploadObservation value)=>
        TryReadR09(line,out value)||TryReadSky(line,out value);

    internal static bool TryReadJson(ReadOnlySpan<byte> json,out MeshUploadObservation value)
    {
        value=default;
        if(json.Length is 0 or >MaximumLineBytes)return false;
        try
        {
            using var document=JsonDocument.Parse(json.ToArray(),new JsonDocumentOptions{MaxDepth=2});
            if(document.RootElement.ValueKind!=JsonValueKind.Object)return false;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var property in document.RootElement.EnumerateObject())
            {
                if(!Fields.Contains(property.Name)||!seen.Add(property.Name))return false;
                if(!NonNumbers.Contains(property.Name)&&property.Value.ValueKind!=JsonValueKind.Null)
                {
                    if(property.Value.ValueKind!=JsonValueKind.Number)return false;
                    var token=property.Value.GetRawText();
                    foreach(var c in token)if(c is <'0' or >'9')return false;
                }
            }
            if(seen.Count!=Fields.Count)return false;
            var parsed=JsonSerializer.Deserialize<MeshUploadObservation>(json,Options);
            if(!Valid(parsed))return false;
            value=parsed;
            return true;
        }
        catch(JsonException){return false;}
        catch(OverflowException){return false;}
    }

    private static bool Valid(in MeshUploadObservation v)
    {
        if(v.SchemaVersion!=1||v.ProducerVersion!=1||v.Kind!="mesh-upload-observation"||v.Scope!="cumulative-owner-lifetime"||
            !Point(v.ObservationPoint)||v.Pid<=0||v.OwnerDomain is not ("r09-renderer-epoch" or "sky-measurement-observer")||
            v.OwnerValue==0||v.CaptureQpc<0||v.QpcFrequency<=0)return false;
        var all=v.FrameSequence.HasValue&&v.PresentedSequence.HasValue&&v.RetiredPresentSequence.HasValue&&
            v.DrawFence.HasValue&&v.PresentFence.HasValue&&v.RetiredPresentFence.HasValue&&v.SubmittedFence.HasValue&&v.CompletedFence.HasValue&&
            v.Custody.HasValue&&v.LedgerOverflowed.HasValue&&v.LedgerHasUnknownSizes.HasValue&&
            v.SuccessfulMeshBufferCreations.HasValue&&v.CreatedBufferWidthBytes.HasValue&&v.MapAttempts.HasValue&&v.SuccessfulMaps.HasValue;
        var any=v.FrameSequence.HasValue||v.PresentedSequence.HasValue||v.RetiredPresentSequence.HasValue||
            v.DrawFence.HasValue||v.PresentFence.HasValue||v.RetiredPresentFence.HasValue||v.SubmittedFence.HasValue||v.CompletedFence.HasValue||
            v.Custody.HasValue||v.LedgerOverflowed.HasValue||v.LedgerHasUnknownSizes.HasValue||
            v.SuccessfulMeshBufferCreations.HasValue||v.CreatedBufferWidthBytes.HasValue||v.MapAttempts.HasValue||v.SuccessfulMaps.HasValue;
        if(!v.Available)return !any&&!v.Usable;
        if(!all||v.Custody>15||v.SuccessfulMaps>v.MapAttempts||v.MapAttempts>v.SuccessfulMeshBufferCreations)return false;
        return v.Usable==(!v.LedgerOverflowed!.Value&&!v.LedgerHasUnknownSizes!.Value&&v.Custody==0);
    }

    private static bool Point(string? value)
    {
        if(value is null||value.Length is 0 or >96)return false;
        foreach(var c in value)if(!char.IsAsciiLetterOrDigit(c)&&c is not ('_' or '-' or '/' or '.' or ':'))return false;
        return true;
    }
}

/// <summary>Bounded offline reader: separate identities only; no owner merging, deltas or pass decisions.</summary>
internal sealed class MeshUploadObservationReader
{
    private readonly HashSet<string> _identities=new(StringComparer.Ordinal);
    internal bool TryAcceptLine(ReadOnlySpan<byte> line,out MeshUploadObservation value)
    {
        value=default;
        if(_identities.Count==MeshUploadObservationContract.MaximumRecords||
            !MeshUploadObservationContract.TryReadLine(line,out var parsed)||!_identities.Add(parsed.Identity))return false;
        value=parsed;
        return true;
    }

    // Dedicated new-family-only stream: R09 mesh envelope or Sky mesh kind only, never mixed raw logs.
    // No unbounded StreamReader.ReadLine and no broad skipping of unrelated resource/GPU records.
    internal MeshUploadObservation[] Read(Stream source)
    {
        var records=new List<MeshUploadObservation>();
        // One extra byte permits CRLF at the full content bound; TryAcceptLine still enforces 8192 content bytes.
        var line=new byte[MeshUploadObservationContract.MaximumLineBytes+1];
        var length=0;
        while(true)
        {
            var next=source.ReadByte();
            if(next<0){if(length!=0)Accept();break;}
            if(next==10){Accept();continue;}
            if(length==line.Length)throw new InvalidDataException("Mesh observation line exceeds byte bound.");
            line[length++]=(byte)next;
        }
        if(records.Count==0)throw new InvalidDataException("No mesh observations supplied.");
        return records.ToArray();

        void Accept()
        {
            var used=length;
            if(used>0&&line[used-1]==13)used--;
            if(!TryAcceptLine(line.AsSpan(0,used),out var value))throw new InvalidDataException("Invalid, duplicate or excessive mesh observation.");
            records.Add(value);
            length=0;
        }
    }
}
