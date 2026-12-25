using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class FaceMesh : IMeshFactory
{
	public const float Side = 220f;

	public const float Foot = 186f;

	public const float Middle = 108.5f;

	public void OnPopulateMesh(VertexBuffer vb)
	{
		Rect contentRect = vb.contentRect;
		Rect uvRect = vb.uvRect;
		vb.AddQuad(new Rect(contentRect.x, contentRect.y, contentRect.width, contentRect.height * (93f / 110f)), vb.vertexColor, new Rect(uvRect.x, uvRect.y + uvRect.height * (17f / 110f), uvRect.width, uvRect.height * (93f / 110f)));
		vb.AddTriangles();
	}
}
