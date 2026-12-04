using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace SLA.Water
{
    public sealed class WaterLensFeature : ScriptableRendererFeature
    {
        Material _material;
        LensPass _pass;

        public override void Create()
        {
            CoreUtils.Destroy(_material);
            var shader = Shader.Find("SLA/WaterLens");
            _material = shader ? CoreUtils.CreateEngineMaterial(shader) : null;
            _pass = new LensPass(_material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!_material || !renderingData.cameraData.camera.TryGetComponent<WaterLens>(out var lens) ||
                !lens.isActiveAndEnabled || !lens.Active) return;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        sealed class LensPass : ScriptableRenderPass
        {
            static readonly int LensState = Shader.PropertyToID("_WaterLensState");
            readonly Material _material;
            readonly MaterialPropertyBlock _properties = new();

            public LensPass(Material material)
            {
                _material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                var lens = frameData.Get<UniversalCameraData>().camera.GetComponent<WaterLens>();
                _properties.SetVector(LensState, lens.Parameters);
                var source = resources.activeColorTexture;
                var descriptor = graph.GetTextureDesc(source);
                descriptor.name = "Water lens camera color";
                descriptor.clearBuffer = false;
                var destination = graph.CreateTexture(descriptor);
                var blit = new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, 0)
                    { propertyBlock = _properties };
                using (var builder = graph.AddBlitPass(blit, passName: "Water lens", returnBuilder: true))
                    builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                resources.cameraColor = destination;
            }
        }
    }
}
