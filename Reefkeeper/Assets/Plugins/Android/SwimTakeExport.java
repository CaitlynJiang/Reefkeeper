package com.reefkeeper.export;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.net.Uri;
import android.os.Environment;
import android.provider.MediaStore;

import java.io.File;
import java.io.FileInputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

public final class SwimTakeExport {
    public static int toDownloads(Activity activity, String folder, String[] names) throws IOException {
        ArrayList<File> recordings = new ArrayList<>();
        for (String name : names) {
            File file = new File(folder, name + ".json");
            if (file.isFile()) recordings.add(file);
        }
        if (recordings.isEmpty()) return 0;

        ContentResolver resolver = activity.getContentResolver();
        ContentValues values = new ContentValues();
        values.put(MediaStore.Downloads.DISPLAY_NAME, "LuckyDive-SwimTakes.zip");
        values.put(MediaStore.Downloads.MIME_TYPE, "application/zip");
        values.put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/");
        values.put(MediaStore.Downloads.IS_PENDING, 1);
        Uri archive = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values);
        if (archive == null) throw new IOException("Cannot create archive in Downloads");
        boolean published = false;
        try {
            try (OutputStream stream = resolver.openOutputStream(archive)) {
                if (stream == null) throw new IOException("Cannot open download for writing");
                try (ZipOutputStream zip = new ZipOutputStream(stream)) {
                    byte[] buffer = new byte[16384];
                    for (File file : recordings) {
                        zip.putNextEntry(new ZipEntry(file.getName()));
                        try (FileInputStream input = new FileInputStream(file)) {
                            int bytes;
                            while ((bytes = input.read(buffer)) != -1) zip.write(buffer, 0, bytes);
                        }
                        zip.closeEntry();
                    }
                }
            }
            values.clear();
            values.put(MediaStore.Downloads.IS_PENDING, 0);
            if (resolver.update(archive, values, null, null) != 1) throw new IOException("Cannot publish archive");
            published = true;
            return recordings.size();
        } finally {
            if (!published) resolver.delete(archive, null, null);
        }
    }
}
