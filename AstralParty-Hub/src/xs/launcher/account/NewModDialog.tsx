import { useEffect, useRef, useState, type FormEvent } from "react";
import { useNavigate } from "react-router-dom";
import {
  closeCreateProjectModal,
  createWorkshopProject,
  isPlatformAdmin,
  usePlatformAccount,
} from "../../../shared/platformAccountClient";
import {
  WORKSHOP_CATEGORIES,
  WORKSHOP_UPLOAD_CHANNEL_PRESETS,
  type WorkshopCategory,
} from "../../../shared/workshopClient";
import { Choice, Swap } from "../controls";
import { modalLayer, useModalKeys } from "../modal";
import { categoryName } from "../modCopy";
import "./account.css";
import { Field, NoteLine, useProblemFocus } from "./parts";

type Category = Exclude<WorkshopCategory, "all">;
type Visibility = "public" | "unlisted" | "private";

const DEFAULT_PLATFORMS = WORKSHOP_UPLOAD_CHANNEL_PRESETS[0].value;
const PAGE_ADDRESS = "astralparty-xingshu.lanxichaxu.cn/xingshu-hub/mod/";

/** 名字里能当网址用的部分；一个字母数字都没有时，用固定的随机后备值避免打字时闪跳。 */
function suggestSlug(name: string, fallback: string): string {
  const ascii = name
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9_-]+/g, "-")
    .replace(/^[_-]+|[_-]+$/g, "")
    .slice(0, 42);
  if (ascii.length >= 2) return ascii;
  return fallback;
}

type Spot = "name" | "slug" | "description" | "file" | "form";

/** 服务器只回一句话。按话里说的是哪一样，写到那一格下面；对不上的写在按钮上面。 */
function spotOf(message: string, withFile: boolean): Spot {
  if (/网址|slug|标识/i.test(message)) return "slug";
  if (/名称|\bname\b/i.test(message)) return "name";
  if (/简介|描述|description/i.test(message)) return "description";
  if (withFile && /文件|压缩包|体积|archive|file/i.test(message)) return "file";
  return "form";
}

function Form({ zh }: { zh: boolean }) {
  const navigate = useNavigate();
  const { user } = usePlatformAccount();
  const [category, setCategory] = useState<Category>("optimization");
  const [name, setName] = useState("");
  const [fallbackSlug] = useState(
    () => `mod-${Math.random().toString(36).slice(2, 8)}`,
  );
  const [slug, setSlug] = useState("");
  const [slugTouched, setSlugTouched] = useState(false);
  const [visibility, setVisibility] = useState<Visibility>("public");
  const [platforms, setPlatforms] = useState<string>(DEFAULT_PLATFORMS);
  const [description, setDescription] = useState("");
  const [withFile, setWithFile] = useState(false);
  const [version, setVersion] = useState("1.0.0");
  const [tags, setTags] = useState("");
  const [externalUrl, setExternalUrl] = useState("");
  const [archiveFile, setArchiveFile] = useState<File | null>(null);
  const [previewFile, setPreviewFile] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const form = useProblemFocus(error);
  const nameInput = useRef<HTMLInputElement>(null);
  const fileFields = useRef<HTMLDivElement>(null);

  useEffect(() => {
    nameInput.current?.focus();
  }, []);

  // 展开的几格多半在按钮那一条下面，勾上以后滚到看得见的地方。
  useEffect(() => {
    if (withFile) fileFields.current?.scrollIntoView({ block: "nearest" });
  }, [withFile]);

  useModalKeys(true, (event) => {
    if (event.key === "Escape" && !busy) closeCreateProjectModal();
  });

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setError("");
    setBusy(true);
    try {
      const created = await createWorkshopProject({
        category,
        name: name.trim(),
        slug: slug.trim() || suggestSlug(name, fallbackSlug),
        visibility,
        description: description.trim(),
        version: version.trim() || "1.0.0",
        platforms,
        tags: withFile ? tags : "",
        externalUrl: withFile ? externalUrl : "",
        archiveFile: withFile ? archiveFile : null,
        previewFile: withFile ? previewFile : null,
      });
      closeCreateProjectModal();
      navigate(`/mod/${encodeURIComponent(created.slug || created.id)}`);
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : String(reason));
      setBusy(false);
    }
  };

  const categories = WORKSHOP_CATEGORIES.filter(
    (item) => item.id !== "all",
  ).map(
    (item) =>
      [item.id as Category, categoryName(item.id, zh)] as [Category, string],
  );
  const owner = user?.displayName || user?.username || "";
  const reviewed = !isPlatformAdmin(user);
  const spot = error ? spotOf(error, withFile) : null;
  const at = (where: Spot) => (spot === where ? error : "");
  const [submitLabel, busyLabel] = zh
    ? ["创建模组页面", "正在创建…"]
    : ["Create this mod’s page", "Creating…"];

  return (
    <div
      className="xs-dialog-backdrop xs-dialog-backdrop--top"
      ref={modalLayer}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget && !busy)
          closeCreateProjectModal();
      }}
    >
      <form
        ref={form}
        className="xs-card xs-dialog xs-acct-dialog xs-acct-dialog--wide"
        role="dialog"
        aria-modal="true"
        aria-busy={busy}
        data-update-busy={busy}
        aria-labelledby="xs-newmod-title"
        onSubmit={(event) => void submit(event)}
      >
        <div className="xs-dialog-text">
          <h2 className="xs-h-page" id="xs-newmod-title">
            {zh ? "发布一个新模组。" : "Publish a new mod."}
          </h2>
          <p className="xs-muted">
            {zh
              ? `先创建模组页面，发布在${owner ? ` ${owner} ` : "你的账号"}名下。文件可以现在上传，也可以之后再传。`
              : `Create the mod’s page under ${owner || "your account"} first. Files can be uploaded now or after the page exists.`}
            {reviewed &&
              (zh
                ? "新模组和新版本通过管理员审核后，才会出现在工坊中。"
                : " New mods and new versions are reviewed by an admin before they appear in the workshop.")}
          </p>
        </div>

        <div className="xs-acct-fields xs-newmod-main">
          <Field label={zh ? "名称" : "Name"} error={at("name")} wide zh={zh}>
            {(control) => (
              <input
                {...control}
                className="xs-input"
                ref={nameInput}
                required
                minLength={2}
                maxLength={80}
                disabled={busy}
                value={name}
                onChange={(event) => {
                  setName(event.target.value);
                  if (!slugTouched)
                    setSlug(suggestSlug(event.target.value, fallbackSlug));
                }}
              />
            )}
          </Field>
          <Field
            label={zh ? "页面网址" : "Page address"}
            error={at("slug")}
            wide
            zh={zh}
          >
            {(control) => (
              <div className="xs-newmod-address">
                <span aria-hidden="true">{PAGE_ADDRESS}</span>
                <input
                  {...control}
                  required
                  pattern="[a-z0-9][a-z0-9_\-]{1,48}"
                  title={
                    zh
                      ? "只能使用小写字母、数字、连字符和下划线，至少 2 个字符，以字母或数字开头。"
                      : "Lowercase letters, digits, hyphens and underscores only; at least 2 characters, starting with a letter or digit."
                  }
                  disabled={busy}
                  value={slug}
                  onChange={(event) => {
                    setSlugTouched(true);
                    setSlug(event.target.value.toLowerCase());
                  }}
                />
              </div>
            )}
          </Field>
          <Field
            label={zh ? "简介（一两句话）" : "A sentence or two about it"}
            error={at("description")}
            wide
            zh={zh}
          >
            {(control) => (
              <textarea
                {...control}
                className="xs-input xs-acct-text"
                required
                minLength={4}
                maxLength={600}
                rows={2}
                disabled={busy}
                value={description}
                onChange={(event) => setDescription(event.target.value)}
              />
            )}
          </Field>
          <div className="xs-acct-field" data-wide>
            <span className="xs-acct-label">
              {zh ? "模组类别" : "What kind of mod this is"}
            </span>
            <Choice<Category>
              label={zh ? "模组类别" : "What kind of mod this is"}
              value={category}
              options={categories}
              disabled={busy}
              onChange={setCategory}
            />
          </div>
          <div className="xs-acct-field">
            <span className="xs-acct-label">
              {zh ? "可见范围" : "Who can see it"}
            </span>
            <Choice<Visibility>
              label={zh ? "可见范围" : "Who can see it"}
              value={visibility}
              options={[
                ["public", zh ? "所有人" : "Everyone"],
                ["unlisted", zh ? "有链接的人" : "People with the link"],
                ["private", zh ? "仅自己" : "Only me"],
              ]}
              disabled={busy}
              onChange={setVisibility}
            />
          </div>
          <Field label={zh ? "支持的平台" : "Platforms"} zh={zh}>
            {(control) => (
              <select
                {...control}
                className="xs-select"
                disabled={busy}
                value={platforms}
                onChange={(event) => setPlatforms(event.target.value)}
              >
                {WORKSHOP_UPLOAD_CHANNEL_PRESETS.map((item) => (
                  <option key={item.value} value={item.value}>
                    {zh ? item.labelZh : item.labelEn}
                  </option>
                ))}
              </select>
            )}
          </Field>
        </div>

        <label className="xs-check">
          <input
            type="checkbox"
            checked={withFile}
            disabled={busy}
            onChange={(event) => {
              setWithFile(event.target.checked);
              // 再勾上时选文件的框是空的，之前选过的也要清掉，不然会传上去一个看不见的文件。
              setArchiveFile(null);
              setPreviewFile(null);
            }}
          />
          <span>
            {zh
              ? "现在上传第一个版本的文件"
              : "Upload the first version’s file now"}
          </span>
        </label>

        {withFile && (
          <div className="xs-acct-fields" ref={fileFields}>
            <Field
              label={
                zh ? "模组文件（.zip 或 .xspkg）" : "Mod file (.zip or .xspkg)"
              }
              hint={
                zh
                  ? "包含 .dll 的插件需经过人工代码审核；在简介中附上源代码地址可加快审核。"
                  : "Plugins that contain a .dll go through manual code review; linking the source in the description speeds that up."
              }
              error={at("file")}
              zh={zh}
            >
              {(control) => (
                <input
                  {...control}
                  className="xs-newmod-file"
                  type="file"
                  accept=".xspkg,.zip,.apmm"
                  disabled={busy}
                  onChange={(event) =>
                    setArchiveFile(event.target.files?.[0] ?? null)
                  }
                />
              )}
            </Field>
            <Field
              label={
                zh
                  ? "预览图（PNG、JPG 或 WebP，选填）"
                  : "Preview image (PNG, JPG or WebP, optional)"
              }
              zh={zh}
            >
              {(control) => (
                <input
                  {...control}
                  className="xs-newmod-file"
                  type="file"
                  accept="image/png,image/jpeg,image/webp"
                  disabled={busy}
                  onChange={(event) =>
                    setPreviewFile(event.target.files?.[0] ?? null)
                  }
                />
              )}
            </Field>
            <Field
              label={
                zh
                  ? "如果没有文件，请填写以 https 开头的下载地址"
                  : "With no file, give a download address starting with https"
              }
              wide
              zh={zh}
            >
              {(control) => (
                <input
                  {...control}
                  className="xs-input"
                  type="url"
                  disabled={busy}
                  value={externalUrl}
                  onChange={(event) => setExternalUrl(event.target.value)}
                />
              )}
            </Field>
            <Field label={zh ? "版本号" : "Version"} zh={zh}>
              {(control) => (
                <input
                  {...control}
                  className="xs-input"
                  disabled={busy}
                  value={version}
                  onChange={(event) => setVersion(event.target.value)}
                />
              )}
            </Field>
            <Field
              label={
                zh
                  ? "标签，用逗号分隔（选填）"
                  : "Tags, comma-separated (optional)"
              }
              zh={zh}
            >
              {(control) => (
                <input
                  {...control}
                  className="xs-input"
                  disabled={busy}
                  value={tags}
                  onChange={(event) => setTags(event.target.value)}
                />
              )}
            </Field>
          </div>
        )}

        <div className="xs-dialog-foot">
          {spot === "form" && <NoteLine note={{ text: error, tone: "error" }} />}
          <button
            type="button"
            className="xs-btn xs-btn--quiet"
            aria-disabled={busy || undefined}
            onClick={() => !busy && closeCreateProjectModal()}
          >
            {zh ? "取消" : "Not now"}
          </button>
          <button
            type="submit"
            className="xs-btn xs-btn--primary"
            aria-disabled={busy || undefined}
            aria-busy={busy || undefined}
          >
            <Swap
              words={[submitLabel, busyLabel]}
              now={busy ? busyLabel : submitLabel}
            />
          </button>
        </div>
      </form>
    </div>
  );
}

/** “发一个新模组”的弹窗。每次打开都是一张空表。 */
export function NewModDialog({ zh }: { zh: boolean }) {
  const { user, createProjectModalOpen } = usePlatformAccount();
  if (!createProjectModalOpen || !user) return null;
  return <Form zh={zh} />;
}
