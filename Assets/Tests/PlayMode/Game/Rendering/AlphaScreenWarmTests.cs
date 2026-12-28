using MajdataPlay.Alpha;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

#nullable enable
namespace MajdataPlay.Tests.Game.Rendering.PlayMode
{
    /// <summary>Checks what is drawn while a chart with screen effects is loaded.</summary>
    public class AlphaScreenWarmTests
    {
        const int SIZE = 64;

        /// <summary>Checks that the glass is broken and visible, and that no value is read before it was set, which logs an error.</summary>
        [Test]
        public void Warm_DrawsBrokenGlass()
        {
            var chart = AlphaSimaiParser.ParseChart("", "", "(120){4}1,<SHATTER*(True,0.8)>2,,<SHATTER*(False)>3,,E");
            var pass = new AlphaScreenRenderFeature.ScreenPass();
            var commands = new CommandBuffer();
            var target = new RenderTexture(SIZE, SIZE, 24);
            var picture = new Texture2D(SIZE, SIZE, TextureFormat.RGBAFloat, false);
            try
            {
                Assert.That(target.Create(), Is.True);
                pass.Warm(commands, target, AlphaSimaiParser.GetTimeline(chart));
                Graphics.ExecuteCommandBuffer(commands);
                var glass = PrivateMember.GetField<MaterialPropertyBlock>(pass, "_glassParameters");
                var (strength, phase) = (glass.GetFloat("_GlassStrength"), glass.GetFloat("_GlassPhase"));
                Assert.That((strength, phase), Is.EqualTo((1f, 0.5f)));

                var map = new RenderTexture(SIZE, SIZE, 0, RenderTextureFormat.ARGBHalf);
                commands.Clear();
                PrivateMember.Invoke(pass, "DrawGlass", commands, new Vector2Int(SIZE, SIZE), strength, phase);
                commands.Blit(AlphaGlassMesh.MapId, map);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = map;
                picture.ReadPixels(new Rect(0, 0, SIZE, SIZE), 0, 0);
                RenderTexture.active = null;
                Object.Destroy(map);

                var (glassPixels, gaps) = (0, 0);
                foreach (var pixel in picture.GetPixels())
                {
                    if (pixel == Color.clear)
                    {
                        gaps++;
                    }
                    else
                    {
                        glassPixels++;
                    }
                }
                Assert.That(glassPixels, Is.GreaterThan(SIZE * SIZE / 10), "shards");
                Assert.That(gaps, Is.GreaterThan(SIZE * SIZE / 20), "gaps between them");
            }
            finally
            {
                pass.Dispose();
                commands.Release();
                Object.Destroy(target);
                Object.Destroy(picture);
            }
        }
    }
}
