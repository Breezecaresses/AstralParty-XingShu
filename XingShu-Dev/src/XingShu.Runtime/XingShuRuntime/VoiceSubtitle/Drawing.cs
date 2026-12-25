using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Drawing : IDisposable
{
	private sealed class Word
	{
		public GTextField Field;

		public Outlined Mesh;
	}

	private const float Sink = 0.355f;

	public readonly GComponent Root = new GComponent();

	private readonly IMeasure _measure;

	private readonly GGraph _back = new GGraph();

	private readonly GGraph _face = new GGraph();

	private readonly Board _board = new Board();

	private readonly List<Word> _words = new List<Word>();

	private int _used;

	public Drawing(IMeasure measure)
	{
		_measure = measure;
		Root.touchable = false;
		_back.touchable = false;
		_back.shape.graphics.meshFactory = _board;
		Root.AddChild(_back);
		_face.touchable = false;
		_face.visible = false;
		_face.shape.graphics.meshFactory = new FaceMesh();
		Root.AddChild(_face);
	}

	public static float Margin(Plan p)
	{
		switch (p.Shape)
		{
		case Shape.Bubble:
		case Shape.Duel:
		case Shape.Side:
			return 62f;
		case Shape.Bar:
			if (!p.Slim)
			{
				return 50f;
			}
			return 26f;
		default:
			return 26f;
		}
	}

	public static bool HasFace(Plan p)
	{
		return p.FaceWidth > 0f;
	}

	public void Draw(Plan p, int seat, float tipX, float tipY, NTexture face)
	{
		_board.Plan = p;
		_board.Seat = seat;
		_board.TipX = tipX;
		_board.TipY = tipY;
		_back.SetSize(Mathf.Max(1f, p.Width), Mathf.Max(1f, p.Height));
		_back.shape.graphics.SetMeshDirty();
		Root.SetSize(p.Width, p.Height);
		for (int i = 0; i < _used; i++)
		{
			_words[i].Field.visible = false;
		}
		_used = 0;
		float left = 0f;
		float height = p.Height;
		float num = 12f;
		Color32 color = Tint.Seats[seat];
		switch (p.Shape)
		{
		case Shape.Caption:
		{
			Tag(p, 0f, 30f, color);
			for (int num12 = 0; num12 < p.Rows.Length; num12++)
			{
				Write(p.Rows[num12], p.Seat, 29f + 56f * (float)num12, p.Size, Tint.White, Tint.Ink, 12f);
			}
			for (int num13 = 0; num13 < p.Small.Length; num13++)
			{
				Write(p.Small[num13], p.Seat + 2f, 29f + 56f * (float)(p.Rows.Length - 1) + 43f + 36f * (float)num13, p.SmallSize, Tint.White, Tint.Ink, 9f);
			}
			if (p.Next.Length > 0)
			{
				Write(p.Next, p.Seat + p.RowWidth + p.NextGap, 34f, p.SmallSize, Tint.White, Tint.Ink, 9f);
			}
			break;
		}
		case Shape.Bar:
		{
			left = 9f;
			float num6 = p.FaceWidth + 18f;
			float num7 = height / 2f;
			bool flag2 = p.Words.Sub.Length > 0;
			Write(p.Words.Name, num6, (flag2 && !p.Slim) ? (num7 - 11f) : num7, p.NameSize, Tint.Ink, color, 0f);
			if (flag2 && p.Slim)
			{
				Write(p.Words.Sub, num6 + p.NameWidth + 8f, num7 + 3f, p.SubSize, Tint.Ink, color, 0f);
			}
			else if (flag2)
			{
				Write(p.Words.Sub, num6 - 2f, num7 + 15f, p.SubSize, Tint.Ink, color, 0f);
			}
			float num8 = p.Seat + num / 2f + 24f;
			float num9 = (p.Slim ? num7 : 29f);
			for (int l = 0; l < p.Rows.Length; l++)
			{
				Write(p.Rows[l], num8, num9 + 46f * (float)l, p.Size, Tint.Ink, Tint.White, 0f);
			}
			for (int m = 0; m < p.Small.Length; m++)
			{
				Write(p.Small[m], num8 + 1f, height - 21f - 29f * (float)(p.Small.Length - 1 - m), p.SmallSize, Tint.Grey, Tint.White, 0f);
			}
			if (p.Next.Length > 0)
			{
				Write(p.Next, num8 + p.RowWidth + p.NextGap, num9 + 3f, p.SmallSize, Tint.Grey, Tint.White, 0f);
			}
			break;
		}
		case Shape.Side:
		{
			float num10 = p.Width - p.Seat;
			left = num10 + num / 2f + (p.Seat - p.FaceWidth) / 2f;
			Tag(p, 18f, -12f, color);
			for (int n = 0; n < p.Rows.Length; n++)
			{
				Write(p.Rows[n], num / 2f + 22f, 35f + 41f * (float)n, p.Size, Tint.Ink, Tint.White, 0f);
			}
			for (int num11 = 0; num11 < p.Small.Length; num11++)
			{
				Write(p.Small[num11], num / 2f + 23f, height - 18f - 26f * (float)(p.Small.Length - 1 - num11), p.SmallSize, Tint.Grey, Tint.White, 0f);
			}
			break;
		}
		case Shape.SideLow:
		{
			left = p.Width - p.FaceWidth - 4f;
			if (p.Named)
			{
				Write(p.Words.Name, p.Width - p.Seat + num + 8f, height / 2f, p.NameSize, Tint.Ink, color, 0f);
			}
			float num5 = num / 2f + 18f;
			Write(p.Rows[0], num5, height / 2f, p.Size, Tint.Ink, Tint.White, 0f);
			if (p.Next.Length > 0)
			{
				Write(p.Next, num5 + p.RowWidth + p.NextGap, height / 2f + 3f, p.SmallSize, Tint.Grey, Tint.White, 0f);
			}
			break;
		}
		default:
		{
			bool flag = p.Shape == Shape.Fallen;
			if (flag)
			{
				Tag(p, 0f, height / 2f, color);
			}
			else
			{
				Tag(p, -12f, -4f, color);
			}
			float num2 = p.Line * (float)p.Rows.Length + 27f * (float)p.Small.Length;
			float num3 = (flag ? ((height - num2) / 2f) : (height - 9f - num2));
			if (p.Next.Length > 0)
			{
				Write(p.Rows[0], p.Body + 26f, num3 + p.Line / 2f, p.Size, Tint.Ink, Tint.White, 0f);
				Write(p.Next, p.Body + 26f + p.RowWidth + p.NextGap, num3 + p.Line / 2f + 3f, p.SmallSize, Tint.Grey, Tint.White, 0f);
				break;
			}
			float num4 = (p.Body + p.Width) / 2f;
			for (int j = 0; j < p.Rows.Length; j++)
			{
				Write(p.Rows[j], num4 - Layout.Width(_measure, p.Rows[j], p.Size) / 2f, num3 + p.Line * ((float)j + 0.5f), p.Size, Tint.Ink, Tint.White, 0f);
			}
			for (int k = 0; k < p.Small.Length; k++)
			{
				Write(p.Small[k], num4 - Layout.Width(_measure, p.Small[k], p.SmallSize) / 2f, num3 + p.Line * (float)p.Rows.Length + 27f * ((float)k + 0.5f) - 3f, p.SmallSize, Tint.Grey, Tint.White, 0f);
			}
			break;
		}
		}
		Portrait(p, left, face);
	}

	private void Portrait(Plan p, float left, NTexture texture)
	{
		_face.visible = texture != null && HasFace(p);
		_face.shape.graphics.texture = (_face.visible ? texture : null);
		if (_face.visible)
		{
			float num = 125f * p.Face / 84f;
			float num2 = num / 220f;
			_face.SetSize(num, num);
			_face.SetXY(Snap(left + p.FaceWidth / 2f - 108.5f * num2), Snap(p.Height + 3f - 186f * num2));
		}
	}

	private void Tag(Plan p, float x, float y, Color32 on)
	{
		float num = ((float)p.NameSize + 16f) * 0.2f;
		float num2 = x + p.TagPad + num / 2f;
		Write(p.Words.Name, num2, y, p.NameSize, Tint.Ink, on, 0f);
		if (p.Words.Sub.Length > 0)
		{
			Write(p.Words.Sub, num2 + p.NameWidth + 8f, y + (float)p.NameSize * 0.1f, p.SubSize, Tint.Ink, on, 0f);
		}
	}

	private void Write(string text, float x, float mid, int size, Color32 color, Color32 rim, float total)
	{
		if (!string.IsNullOrEmpty(text))
		{
			if (_used == _words.Count)
			{
				_words.Add(New());
			}
			Word word = _words[_used++];
			GTextField field = word.Field;
			field.visible = true;
			field.text = "";
			TextFormat textFormat = field.textFormat;
			textFormat.size = size;
			textFormat.color = color;
			field.textFormat = textFormat;
			word.Mesh.Rim = ((total > 0f) ? total : Math.Max(4f, (float)size * 0.2f)) / 2f;
			word.Mesh.Color = rim;
			field.text = text;
			float scaleFactor = UIContentScaler.scaleFactor;
			field.SetXY(Snap(x) - 2f, Snap(mid + (float)size * 0.355f) - Mathf.Floor((float)size * scaleFactor) / scaleFactor - 2f);
		}
	}

	private Word New()
	{
		Word word = new Word();
		GTextField gTextField = (word.Field = new GTextField());
		gTextField.touchable = false;
		gTextField.singleLine = true;
		TextFormat textFormat = gTextField.textFormat;
		textFormat.font = "JingNanBoBoHei";
		gTextField.textFormat = textFormat;
		NGraphics graphics = gTextField.displayObject.graphics;
		word.Mesh = new Outlined(graphics.meshFactory);
		graphics.meshFactory = word.Mesh;
		Root.AddChild(gTextField);
		return word;
	}

	private static float Snap(float v)
	{
		float scaleFactor = UIContentScaler.scaleFactor;
		return Mathf.Round(v * scaleFactor) / scaleFactor;
	}

	public void Fade(float seen)
	{
		if (_board.Seen != seen)
		{
			_board.Seen = seen;
			_back.shape.graphics.SetMeshDirty();
		}
	}

	public void Release()
	{
		if (!_face.isDisposed)
		{
			_face.shape.graphics.texture = null;
			_face.visible = false;
		}
	}

	public void Dispose()
	{
		Release();
		Root.Dispose();
	}
}
