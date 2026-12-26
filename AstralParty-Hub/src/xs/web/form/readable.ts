/** 选好以后又重新打包过的文件，浏览器不让再读，上传时只会说连接不上。所以上传以前先试着读一下。 */
export const readable = (file: File) => file.slice(0, 1).arrayBuffer().then(() => true, () => false);

export const changedWords = (zh: boolean) => (zh ? '这个文件在选择以后有改动，请重新选择。' : 'This file changed after you chose it. Choose it again.');
