using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Outlined : IMeshFactory
{
	private readonly IMeshFactory _plain;

	public float Rim;

	public Color32 Color;

	public Outlined(IMeshFactory plain)
	{
		_plain = plain;
	}

	public void OnPopulateMesh(VertexBuffer vb)
	{
		_plain.OnPopulateMesh(vb);
		int count = vb.vertices.Count;
		if (count != 0 && !(Rim <= 0f))
		{
			VertexBuffer vertexBuffer = VertexBuffer.Begin(vb);
			bool flag = Rim > 4f;
			Copy(vb, vertexBuffer, count, flag ? 12 : 8, Rim);
			if (flag)
			{
				Copy(vb, vertexBuffer, count, 8, Rim * 0.5f);
			}
			vb.triangles.Clear();
			vb.Insert(vertexBuffer);
			vb.AddTriangles();
			vertexBuffer.End();
		}
	}

	private void Copy(VertexBuffer from, VertexBuffer to, int n, int times, float far)
	{
		List<Vector3> vertices = from.vertices;
		List<Vector3> vertices2 = to.vertices;
		List<Color32> colors = to.colors;
		Color32 color = Color;
		for (int i = 0; i < times; i++)
		{
			double num = ((double)i + 0.5) * 2.0 * Math.PI / (double)times;
			float num2 = (float)Math.Cos(num) * far;
			float num3 = (float)Math.Sin(num) * far;
			for (int j = 0; j < n; j++)
			{
				Vector3 item = vertices[j];
				item.x += num2;
				item.y += num3;
				vertices2.Add(item);
				colors.Add(color);
			}
			to.uvs.AddRange(from.uvs);
		}
	}
}
