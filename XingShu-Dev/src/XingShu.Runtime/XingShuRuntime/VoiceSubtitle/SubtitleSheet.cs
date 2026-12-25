using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class SubtitleSheet : IDisposable
{
	private sealed class Part
	{
		private readonly GImage _dark = new GImage();

		private readonly GImage _body = new GImage();

		public readonly List<DisplayObject> Items = new List<DisplayObject>();

		public RenderTexture Target;

		private NTexture _texture;

		public Part(GComponent view)
		{
			_dark.blendMode = BlendMode.Multiply;
			_body.blendMode = BlendMode.One_OneMinusSrcAlpha;
			view.AddChild(_dark);
			view.AddChild(_body);
		}

		public void Fade(float s)
		{
			s = Mathf.Clamp01(s);
			float num = Mathf.Pow(s, 1.6f);
			float num2 = ((num <= 0.0031308f) ? (num * 12.92f) : (1.055f * Mathf.Pow(num, 5f / 12f) - 0.055f));
			_dark.visible = s < 0.995f;
			_dark.alpha = Mathf.Pow(s, 0.75f);
			_body.color = new Color(num2, num2, num2);
			_body.alpha = num;
		}

		public void Fit(int width, int height, Rect area, float pad)
		{
			if (Target == null || Target.width != width || Target.height != height)
			{
				Drop();
				Target = NewTarget(width, height);
				_texture = new NTexture(Target, null, 1f, _updown);
				_dark.texture = _texture;
				_body.texture = _texture;
			}
			_dark.SetSize(area.width, area.height);
			_body.SetSize(area.width, area.height);
			_dark.SetXY(0f - pad, 0f - pad);
			_body.SetXY(0f - pad, 0f - pad);
		}

		public void Drop()
		{
			_dark.texture = null;
			_body.texture = null;
			if (_texture != null)
			{
				_texture.Dispose();
			}
			_texture = null;
			Target = null;
		}
	}

	public readonly GComponent View = new GComponent();

	public static string Report = "";

	private readonly Part _board;

	private readonly Part _words;

	private float _scale;

	private Rect _area;

	private Matrix4x4 _local;

	private static Material _shapes;

	private static Material _glyphs;

	private static int _updown;

	public static bool Usable
	{
		get
		{
			if (_updown == 0)
			{
				SelfTest();
			}
			return _updown != 9;
		}
	}

	public bool Stale
	{
		get
		{
			if (!(_board.Target == null) && _board.Target.IsCreated() && !(_words.Target == null) && _words.Target.IsCreated())
			{
				return _scale != UIContentScaler.scaleFactor;
			}
			return true;
		}
	}

	public SubtitleSheet()
	{
		View.touchable = false;
		_board = new Part(View);
		_words = new Part(View);
	}

	public void SetFade(float board, float words)
	{
		_board.Fade(board);
		_words.Fade(words);
	}

	public void Bake(GComponent source, float width, float height, float margin)
	{
		float scaleFactor = UIContentScaler.scaleFactor;
		float num = Mathf.Ceil(margin * scaleFactor) / scaleFactor;
		int num2 = Mathf.CeilToInt((width + num * 2f) * scaleFactor);
		int num3 = Mathf.CeilToInt((height + num * 2f) * scaleFactor);
		_board.Items.Clear();
		_words.Items.Clear();
		Collect(source.displayObject);
		Compose();
		for (int i = 0; i < _board.Items.Count; i++)
		{
			_board.Items[i].graphics.UpdateMesh();
		}
		_area = new Rect(0f - num, num - (float)num3 / scaleFactor, (float)num2 / scaleFactor, (float)num3 / scaleFactor);
		_local = source.displayObject.cachedTransform.worldToLocalMatrix;
		_board.Fit(num2, num3, _area, num);
		Paint(_board.Target, _area, _local, _board.Items);
		_words.Fit(num2, num3, _area, num);
		Paint(_words.Target, _area, _local, _words.Items);
		_scale = scaleFactor;
	}

	public void Rewrite()
	{
		Compose();
		Paint(_words.Target, _area, _local, _words.Items);
	}

	private void Compose()
	{
		for (int i = 0; i < 4; i++)
		{
			bool flag = false;
			for (int j = 0; j < _words.Items.Count; j++)
			{
				if (((TextField)_words.Items[j]).Redraw())
				{
					flag = true;
				}
			}
			if (!flag)
			{
				break;
			}
		}
	}

	private void Collect(DisplayObject o)
	{
		if (o == null || !o.visible)
		{
			return;
		}
		if (o.graphics != null)
		{
			((o is TextField) ? _words : _board).Items.Add(o);
		}
		if (o is Container container)
		{
			for (int i = 0; i < container.numChildren; i++)
			{
				Collect(container.GetChildAt(i));
			}
		}
	}

	private static RenderTexture NewTarget(int width, int height)
	{
		RenderTexture renderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
		renderTexture.filterMode = FilterMode.Bilinear;
		renderTexture.wrapMode = TextureWrapMode.Clamp;
		renderTexture.useMipMap = false;
		renderTexture.hideFlags = HideFlags.DontSave;
		renderTexture.Create();
		return renderTexture;
	}

	private static Material NewMaterial(string shader)
	{
		Material material = new Material(ShaderConfig.GetShader(shader));
		material.hideFlags = HideFlags.DontSave;
		return material;
	}

	private static void Paint(RenderTexture target, Rect area, Matrix4x4 local, List<DisplayObject> items)
	{
		if (_shapes == null)
		{
			_shapes = NewMaterial(ShaderConfig.imageShader);
		}
		if (_glyphs == null)
		{
			_glyphs = NewMaterial(ShaderConfig.textShader);
		}
		RenderTexture active = RenderTexture.active;
		bool sRGBWrite = GL.sRGBWrite;
		RenderTexture.active = target;
		GL.sRGBWrite = true;
		GL.PushMatrix();
		try
		{
			GL.Clear(clearDepth: false, clearColor: true, new Color(0f, 0f, 0f, 0f));
			GL.LoadPixelMatrix(area.xMin, area.xMax, area.yMin, area.yMax);
			for (int i = 0; i < 2; i++)
			{
				for (int j = 0; j < items.Count; j++)
				{
					NGraphics graphics = items[j].graphics;
					Texture texture = ((graphics.texture == null) ? null : graphics.texture.nativeTexture);
					if (texture == null || graphics.mesh == null || graphics.mesh.vertexCount == 0)
					{
						continue;
					}
					bool flag = graphics.shader == ShaderConfig.textShader;
					Material material = (flag ? _glyphs : _shapes);
					material.mainTexture = texture;
					material.SetFloat("_ColorMask", (i == 0) ? 14f : 1f);
					material.SetFloat("_BlendSrcFactor", (i == 0) ? 5f : 1f);
					material.SetFloat("_BlendDstFactor", 10f);
					if (!flag)
					{
						Texture alphaTexture = graphics.texture.alphaTexture;
						if (alphaTexture != null)
						{
							material.EnableKeyword("COMBINED");
							material.SetTexture("_AlphaTex", alphaTexture);
						}
						else
						{
							material.DisableKeyword("COMBINED");
						}
					}
					if (material.SetPass(0))
					{
						Graphics.DrawMeshNow(graphics.mesh, local * items[j].cachedTransform.localToWorldMatrix);
					}
				}
			}
		}
		finally
		{
			GL.PopMatrix();
			GL.sRGBWrite = sRGBWrite;
			RenderTexture.active = active;
		}
	}

	private static void SelfTest()
	{
		_updown = 9;
		RenderTexture renderTexture = null;
		Texture2D texture2D = null;
		FairyGUI.Shape shape = new FairyGUI.Shape();
		try
		{
			Color32 color = new Color32(128, 128, 128, byte.MaxValue);
			shape.SetXY(0f, 0f);
			shape.SetSize(8f, 4f);
			shape.DrawRect(0f, color, color);
			shape.graphics.UpdateMesh();
			List<DisplayObject> list = new List<DisplayObject>();
			list.Add(shape);
			renderTexture = NewTarget(8, 8);
			Paint(renderTexture, new Rect(0f, -8f, 8f, 8f), Matrix4x4.identity, list);
			texture2D = Read(renderTexture);
			Color32 color2 = texture2D.GetPixel(4, 6);
			Color32 color3 = texture2D.GetPixel(4, 1);
			Report = string.Concat("上半 ", color2, "，下半 ", color3);
			Color32 color4 = ((color2.a > color3.a) ? color2 : color3);
			Color32 color5 = ((color2.a > color3.a) ? color3 : color2);
			if (color4.a > 250 && color5.a < 5 && Math.Abs(color4.r - 128) < 12)
			{
				_updown = ((color2.a > color3.a) ? 1 : (-1));
			}
		}
		catch (Exception ex)
		{
			Report = VoiceTap.OneLine(ex);
		}
		finally
		{
			shape.Dispose();
			if (texture2D != null)
			{
				UnityEngine.Object.Destroy(texture2D);
			}
			if (renderTexture != null)
			{
				UnityEngine.Object.Destroy(renderTexture);
			}
		}
	}

	private static Texture2D Read(RenderTexture target)
	{
		RenderTexture active = RenderTexture.active;
		RenderTexture.active = target;
		try
		{
			Texture2D texture2D = new Texture2D(target.width, target.height, TextureFormat.RGBA32, mipChain: false);
			texture2D.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0, recalculateMipMaps: false);
			return texture2D;
		}
		finally
		{
			RenderTexture.active = active;
		}
	}

	public void Dispose()
	{
		_board.Drop();
		_words.Drop();
		View.Dispose();
	}
}
