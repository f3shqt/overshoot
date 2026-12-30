// Matte rock, paths and grass take their colours from the generated triangles.
import sbox.surface.v1;

public struct MeadowPaint
{
    public float4 Color : COLOR0;
}

[Features( FeatureSet.Sbox ), VertexLayout( VertexLayout.Standard ), Stream( Stream.Color )]
public struct Meadow : ISurface
{
    typealias Varyings = MeadowPaint;

    public void Vertex( inout WorldVertexInput vertex, inout Varyings paint )
    {
        paint.Color.rgb = SrgbGammaToLinear( paint.Color.rgb );
    }

    public void Evaluate( SurfaceInput<Varyings> input, inout SurfaceOutput surface )
    {
        surface.Albedo = input.Varyings.Color.rgb * input.VertexTint.rgb;
        surface.Opacity = input.VertexTint.a;
        surface.Roughness = 0.95;
        surface.Metalness = 0;
        surface.AmbientOcclusion = 1;
        surface.Specular = false;
        surface.SpecularScale = 0;
    }
}
