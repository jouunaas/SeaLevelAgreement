"""Import the supplied fish and shark FBXs, including their embedded animation clips."""
from pathlib import Path
import sys
from zipfile import ZipFile

destination = Path(__file__).resolve().parents[1] / "Assets/SLA/Resources/SLA/LocalMarine"
names = {"Fish1.fbx", "Fish2.fbx", "Fish3.fbx", "Shark.fbx"}

with ZipFile(sys.argv[1]) as archive:
    models = {Path(path).name: path for path in archive.namelist() if Path(path).name in names}
    if names != models.keys():
        raise SystemExit("Expected Fish1.fbx, Fish2.fbx, Fish3.fbx and Shark.fbx in the archive")
    destination.mkdir(parents=True, exist_ok=True)
    for model, path in models.items():
        (destination / model).write_bytes(archive.read(path))
