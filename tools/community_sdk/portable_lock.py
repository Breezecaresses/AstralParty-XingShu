"""Windows x64 preview inputs. Keep each release URL, byte length and SHA-256 together.

CPython: https://www.python.org/ftp/python/index-windows.json (pythoncore-3.14-64)
Wheels: version-specific https://pypi.org/pypi/{name}/{version}/json
These are maintainer inputs only. The distributed SDK never downloads packages.
"""
from typing import NamedTuple


class Input(NamedTuple):
    name: str
    version: str
    url: str
    size: int
    digest: str

    @property
    def filename(self):
        return self.url.rsplit("/", 1)[1]


INPUTS = (
    Input("CPython", "3.14.11",
          "https://www.python.org/ftp/python/3.14.11/python-3.14.11-amd64.zip",
          33331552, "3cc72b5a42e613a1927f9fcf8c595760164fb488ec86db37bda4d6c6f0e75d6e"),
    Input("UnityPy", "1.25.0",
          "https://files.pythonhosted.org/packages/60/d6/c48e3953fec7529b3fd454a37da6b8f79d342f2048b093898a2ad2094e2e/unitypy-1.25.0-cp314-cp314-win_amd64.whl",
          414015, "163404965b7784f34e1bd944e55a511569b53b6ab4a28c12c3b1ddaff54396b6"),
    Input("Pillow", "12.2.0",
          "https://files.pythonhosted.org/packages/cd/8b/601e6566b957ca50e28725cb6c355c59c2c8609751efbecd980db44e0349/pillow-12.2.0-cp314-cp314-win_amd64.whl",
          7217400, "4e6c62e9d237e9b65fac06857d511e90d8461a32adcc1b9065ea0c0fa3a28150"),
    Input("fsspec", "2026.4.0",
          "https://files.pythonhosted.org/packages/d5/0c/043d5e551459da400957a1395e0febbf771446ff34291afcbe3d8be2a279/fsspec-2026.4.0-py3-none-any.whl",
          203402, "11ef7bb35dab8a394fde6e608221d5cf3e8499401c249bebaeaad760a1a8dec2"),
    Input("attrs", "26.1.0",
          "https://files.pythonhosted.org/packages/64/b4/17d4b0b2a2dc85a6df63d1157e028ed19f90d4cd97c36717afef2bc2f395/attrs-26.1.0-py3-none-any.whl",
          67548, "c647aa4a12dfbad9333ca4e71fe62ddc36f4e63b2d260a37a8b83d2f043ac309"),
    Input("lz4", "4.4.5",
          "https://files.pythonhosted.org/packages/18/2c/8332080fd293f8337779a440b3a143f85e374311705d243439a3349b81ad/lz4-4.4.5-cp314-cp314-win_amd64.whl",
          101497, "92159782a4502858a21e0079d77cdcaade23e8a5d252ddf46b0652604300d7be"),
    Input("Brotli", "1.2.0",
          "https://files.pythonhosted.org/packages/f5/10/56978295c14794b2c12007b07f3e41ba26acda9257457d7085b0bb3bb90c/brotli-1.2.0-cp314-cp314-win_amd64.whl",
          375639, "e7c0af964e0b4e3412a0ebf341ea26ec767fa0b4cf81abb5e897c9338b5ad6a3"),
    Input("texture2ddecoder", "1.0.6",
          "https://files.pythonhosted.org/packages/ac/f8/cbbefcb1b3435aea8ef1b3d65622c933f79ea7c70af4d4571f667277cc86/texture2ddecoder-1.0.6-cp311-abi3-win_amd64.whl",
          64500, "1bad8209d9dfbfc7daf13ea2e545236ea2bbc1e423b2992b6e7563909975a47b"),
)
