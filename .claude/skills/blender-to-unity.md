---
name: blender-to-unity
description: Blender'da 3D modelleme, low-poly optimizasyon ve Unity'ye hatasız FBX aktarım kuralları. Blender veya 3D asset görevlerinde otomatik uygula.
---

# Blender -> Unity Game Jam Standartları

1. **Kaynak vs Oyun Dosyası:** Ham `.blend` dosyasını `ArtSource/Blender/` klasörüne kaydet. Unity'nin kullanacağı `.fbx` çıktısını ise `Assets/Models/<Kategori>/` içine export et.
2. **Ölçek ve Rotasyon (Kritik):**
   - Sahne birimini `Metric` ve `Unit Scale: 1.0` olarak tut.
   - Export almadan önce mutlaka `Ctrl + A -> All Transforms` (Apply Location, Rotation & Scale) uygula.
   - Pivot (Origin) noktasını karakter/bina modellerinde tam taban merkezine (`Z=0`), kapı/tekerlek gibi hareketli parçalarda menteşe eksenine al.
3. **Low-Poly Optimizasyon:**
   - Çevre objelerini (props) 500–2.000 üçgen (tris), ana karakterleri 5.000–12.000 üçgen aralığında tut.
   - Normallerin dışa baktığından (`Recalculate Outside`) emin ol.
4. **FBX Export Ayarları:**
   - `Selected Objects` açık, `Apply Scalings: FBX Units Scale`, `Apply Transform` işaretli olsun.
5. **Materyal İsimlendirme:**
   - `Material.001` gibi varsayılan isimler bırakma; Unity'de otomatik eşleşmesi için `M_TasDuvar`, `M_AhsapSandik` gibi net isimler ver.